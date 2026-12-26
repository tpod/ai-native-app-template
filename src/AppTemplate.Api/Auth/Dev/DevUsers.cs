using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.Users;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>
/// Creates real users and sets their real roles, through the same actions an administrator uses. Only the proof of who
/// someone is is missing.
/// </summary>
/// <remarks>
/// One change at a time: Development is a single process, and a page that opens with several parallel calls must not
/// race to create one user. A change that has started also finishes when the caller goes away, so no user is left
/// registered without the roles that belong with it.
/// </remarks>
internal sealed class DevUsers(UserProvisioning provisioning, ActionRunner runner, IServiceScopeFactory scopes) : IDisposable
{
    public const string Issuer = "dev";
    public const string Reason = "Dev sign-in";

    private const int MaxAttempts = 3;

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>The user <see cref="DevInput.AgentName"/>, created when absent and given back its admin role when that is gone.</summary>
    public Task<OneOf<UserId, AppError>> EnsureAgentAsync(CancellationToken ct) => OneAtATime(EnsureAgentCoreAsync, ct);

    /// <param name="username">From <see cref="DevInput.Username"/>.</param>
    /// <param name="roles">Exactly the roles to hold, or null to leave them alone. A new user without stated roles becomes an administrator.</param>
    public Task<OneOf<UserId, AppError>> SignInAsync(string username, IReadOnlySet<Role>? roles, CancellationToken ct)
        => OneAtATime(
            async () =>
            {
                // First, so there is always another administrator and no role change can meet the last-admin rule.
                var agent = await EnsureAgentCoreAsync();
                return agent.IsT1
                    ? agent
                    : await EnsureAsync(username, (created, current) => (IEnumerable<Role>?)roles ?? (created ? [Role.Admin] : current));
            },
            ct);

    public void Dispose() => _gate.Dispose();

    private Task<OneOf<UserId, AppError>> EnsureAgentCoreAsync()
        => EnsureAsync(DevInput.AgentName, static (_, current) => current.Append(Role.Admin));

    private async Task<OneOf<UserId, AppError>> OneAtATime(Func<Task<OneOf<UserId, AppError>>> work, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await work();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <param name="wanted">The roles to hold, given whether the user is new and which roles they hold now.</param>
    private async Task<OneOf<UserId, AppError>> EnsureAsync(string username, Func<bool, IReadOnlyList<Role>, IEnumerable<Role>> wanted)
    {
        var provisioned = await provisioning.EnsureAsync(Issuer, username, username, Reason, CancellationToken.None);
        if (provisioned.TryPickT1(out var error, out var user))
        {
            return OneOf<UserId, AppError>.FromT1(error);
        }

        var current = await RolesOfAsync(user.Id);
        var target = wanted(user.Created, current).ToHashSet();
        (string Action, object Input)[] changes =
        [
            .. target.Except(current).Select(r => ("grant_role", (object)new GrantRoleInput(user.Id.Value, r))),
            .. current.Except(target).Select(r => ("revoke_role", (object)new RevokeRoleInput(user.Id.Value, r))),
        ];
        foreach (var (action, input) in changes)
        {
            if (await ChangeRoleAsync(action, input) is { } refused)
            {
                return OneOf<UserId, AppError>.FromT1(refused);
            }
        }

        return user.Id;
    }

    /// <summary>
    /// Runs the change again when someone else changed the user at the same moment: giving up would leave a new user
    /// registered without the roles that belong with it.
    /// </summary>
    private async Task<AppError?> ChangeRoleAsync(string action, object input)
    {
        for (var attempt = 1; ; attempt++)
        {
            var changed = await runner.RunAsync(action, input, Reason, CancellationToken.None, Cause.External("sign-in"));
            if (!changed.TryPickT1(out var error, out _))
            {
                return null;
            }

            if (error is not PreviewStale || attempt == MaxAttempts)
            {
                return error;
            }
        }
    }

    private async Task<IReadOnlyList<Role>> RolesOfAsync(UserId id)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users.Where(u => u.Id == id).SelectMany(u => u.Roles).Select(r => r.Role).ToListAsync();
    }
}
