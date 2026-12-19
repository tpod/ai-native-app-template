using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Users;

/// <summary>Setup steps and readers shared by the Users tests.</summary>
public abstract class UserTestBase : ApiTestBase
{
    // No fixtures: these tests exercise only the real app's actions.
    protected override ApiFactory CreateFactory() => new(includeFixtures: false);

    /// <summary>The <c>result</c> of a successful execute: the saved user as a <c>UserDto</c>.</summary>
    protected static JsonElement ResultOf(ApiResponse execute) => execute.Body.GetProperty("result");

    protected static List<string?> RolesOf(JsonElement user) => [.. user.GetProperty("roles").EnumerateArray().Select(r => r.GetString())];

    /// <summary>The <c>details.reason</c> of a <c>preview.stale</c> error.</summary>
    protected static string? StaleReasonOf(ApiResponse execute) => execute.Body.GetProperty("details").GetProperty("reason").GetString();

    /// <summary>The user as <c>list_users</c> returns it now.</summary>
    protected async Task<JsonElement> GetUser(Guid userId)
    {
        var q = await Query("list_users", new { });
        q.ShouldSucceed();
        return q.Body.EnumerateArray().Where(u => u.GetProperty("id").GetGuid() == userId).ShouldHaveSingleItem();
    }

    protected static List<string?> WarningCodesOf(ApiResponse preview)
        => [.. preview.Body.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString())];

    /// <summary>The ids in a <c>rule.blocked</c> error.</summary>
    protected static List<string?> BlockingRulesOf(ApiResponse blocked)
        => [.. blocked.Body.GetProperty("details").GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString())];

    /// <summary>
    /// Calls a handler for a user who may manage users without being an administrator. Only admin holds
    /// <c>users.manage</c> today, so over HTTP the permission check stops such a user first.
    /// </summary>
    protected async Task<T> AsManagerWhoIsNotAdmin<T>(Func<ActionContext, Task<T>> call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var manager = UserId.From(Factory.CreateUser("manager", Role.Member));
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await call(new ActionContext(db, Factory.Time, replayIds: null, TestContext.Current.CancellationToken)
        {
            User = new CurrentUser(manager, new HashSet<Role> { Role.Member }, AppScopes.All),
        });
    }

    /// <summary>The user's history rows, oldest first.</summary>
    protected async Task<JsonElement> GetUserHistory(Guid userId)
    {
        var q = await Query("get_history", new { aggregateType = "User", aggregateId = userId.ToString() });
        q.ShouldSucceed();
        return q.Body;
    }
}
