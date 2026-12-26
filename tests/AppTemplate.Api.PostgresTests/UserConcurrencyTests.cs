using System.Net;
using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Real parallel writers that want the same unique row: one wins, and the other gets an answer it can act on.</summary>
public sealed class UserConcurrencyTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    [Fact]
    public async Task RegisterUser_SameLoginInParallel_OneWinsOneIsStale()
    {
        var input = new { name = "Alice", issuer = "idp", subject = "alice-1" };

        var stale = await ExecuteTwiceInParallel("register_user", input);

        ReasonOf(stale).ShouldBeOneOf("concurrent_write", "domain_error");
        await using var db = NewContext();
        var issuer = LoginIssuer.Create("idp").AsT0;
        (await db.Users.CountAsync(u => u.Logins.Any(l => l.Issuer == issuer), Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task GrantRole_SameRoleInParallel_OneWinsOneIsStale()
    {
        Guid bob;
        await using (var setup = NewContext())
        {
            bob = TestUsers.Insert(setup, "bob");
        }

        var stale = await ExecuteTwiceInParallel("grant_role", new { userId = bob, role = "member" });

        ReasonOf(stale).ShouldBeOneOf("concurrent_write", "version_changed");
        await using var db = NewContext();
        var id = UserId.From(bob);
        var user = await db.Users.AsNoTracking().Include(u => u.Roles).SingleAsync(u => u.Id == id, Ct);
        user.Roles.ShouldHaveSingleItem().Role.ShouldBe(Role.Member);
        (await db.History.CountAsync(h => h.EventType == "user.role_granted", Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task EnsureAsync_SameLoginInParallel_BothReturnOneUser()
    {
        var provisioning = Services.GetRequiredService<UserProvisioning>();

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => provisioning.EnsureAsync("idp", "alice-1", "Alice", "First sign-in.", Ct), Ct)));

        results.Length.ShouldBe(8);
        results.ShouldAllBe(r => r.IsT0);
        results.Select(r => r.AsT0.Id).Distinct().Count().ShouldBe(1);
        results.Count(r => r.AsT0.Created).ShouldBe(1);
    }

    /// <summary>
    /// Each execute may keep only the administrator the other one removes. Called by the system, so that losing the
    /// role does not also cost a caller the permission to execute.
    /// </summary>
    [Fact]
    public async Task RevokeRole_BothAdminsInParallel_OneAdminStays()
    {
        Guid alice, bob;
        await using (var setup = NewContext())
        {
            TestUsers.SetRoles(setup, AdminId);
            alice = TestUsers.Insert(setup, "alice", Role.Admin);
            bob = TestUsers.Insert(setup, "bob", Role.Admin);
        }

        var runner = Services.GetRequiredService<ActionRunner>();

        var results = await Task.WhenAll(new[] { alice, bob }
            .Select(id => Task.Run(() => runner.RunAsync("revoke_role", new { userId = id, role = "admin" }, "Test", Ct, Cause.Job("test")), Ct)));

        results.Count(r => r.IsT0).ShouldBe(1);
        (results.Single(r => r.IsT1).AsT1 is PreviewStale or UserLastAdmin).ShouldBeTrue();
        await using var db = NewContext();
        (await db.Users.CountAsync(u => u.Roles.Any(r => r.Role == Role.Admin), Ct)).ShouldBe(1);
    }

    private static string? ReasonOf(JsonElement stale) => stale.GetProperty("details").GetProperty("reason").GetString();

    /// <summary>Two previews, both executed at once. Checks that one succeeds and returns the other's <c>preview.stale</c> body.</summary>
    private async Task<JsonElement> ExecuteTwiceInParallel(string action, object input)
    {
        var first = await Preview(action, input);
        var second = await Preview(action, input);
        first.Status.ShouldBe(HttpStatusCode.OK, first.Body.ToString());
        second.Status.ShouldBe(HttpStatusCode.OK, second.Body.ToString());

        var results = await Task.WhenAll(new[] { first, second }
            .Select(p => Execute(action, input, p.Body.GetProperty("previewToken").GetString())));

        results.Count(r => r.Status == HttpStatusCode.OK).ShouldBe(1, string.Join(Environment.NewLine, results.Select(r => r.Body.ToString())));
        var loser = results.Where(r => r.Status != HttpStatusCode.OK).ShouldHaveSingleItem();
        loser.Status.ShouldBe(HttpStatusCode.Conflict);
        loser.Body.GetProperty("code").GetString().ShouldBe("preview.stale");
        return loser.Body;
    }
}
