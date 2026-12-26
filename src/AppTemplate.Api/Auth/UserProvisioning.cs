using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.Users;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;

namespace AppTemplate.Api.Auth;

/// <param name="Created">True when this call registered the user.</param>
public sealed record ProvisionedUser(UserId Id, bool Created);

/// <summary>
/// Turns a verified login into a user, for a sign-in provider to call on every sign-in. Registers the user the first
/// time, through <c>register_user</c>, so history shows it. Grants no roles.
/// </summary>
public sealed class UserProvisioning(IServiceScopeFactory scopes, ActionRunner runner)
{
    private const int MaxAttempts = 3;

    /// <param name="name">Used only when the user is new; a later sign-in never renames a user.</param>
    /// <param name="reason">Why the user is registered; stored in history.</param>
    public async Task<OneOf<ProvisionedUser, AppError>> EnsureAsync(
        string issuer, string subject, string name, string reason, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            if (await FindAsync(issuer, subject, ct) is { } existing)
            {
                return new ProvisionedUser(existing, Created: false);
            }

            var run = await runner.RunAsync("register_user", new RegisterUserInput(name, issuer, subject), reason, ct, Cause.External("sign-in"));
            if (run.TryPickT0(out var response, out var error))
            {
                return new ProvisionedUser(UserId.From(((UserDto)response.Result!).Id), Created: true);
            }

            // Two first requests of one person race: the loser looks again and finds the winner's user.
            if (error is not (UserLoginTaken or PreviewStale) || attempt == MaxAttempts)
            {
                return OneOf<ProvisionedUser, AppError>.FromT1(error);
            }
        }
    }

    /// <summary>Null also when the login is malformed; <c>register_user</c> then reports what is wrong with it.</summary>
    private async Task<UserId?> FindAsync(string issuer, string subject, CancellationToken ct)
    {
        if (!LoginIssuer.Create(issuer).TryPickT0(out var loginIssuer, out _)
            || !LoginSubject.Create(subject).TryPickT0(out var loginSubject, out _))
        {
            return null;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await UserLookup.FindLoginHolder(db, loginIssuer, loginSubject, ct);
    }
}
