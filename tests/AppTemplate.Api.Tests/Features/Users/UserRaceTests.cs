using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Users;

/// <summary>Another writer inserts the same unique row between an execute's checks and its save.</summary>
public sealed class UserRaceTests : UserTestBase
{
    private readonly BeforeNextSave _otherWriter = new();

    protected override void ConfigureServices(IServiceCollection services) => Factory.Interceptors.Add(_otherWriter);

    [Fact]
    public async Task Execute_LoginTakenDuringSave_ReturnsStaleConcurrentWrite()
    {
        var input = new { name = "alice", issuer = "test", subject = "alice" };
        var p = await Preview("register_user", input);
        _otherWriter.Run(() => Factory.CreateUser("alice"));

        var e = await Execute("register_user", input, TokenOf(p));

        _otherWriter.HasRun.ShouldBeTrue();
        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("concurrent_write");
    }

    [Fact]
    public async Task Execute_SameRoleGrantedDuringSave_ReturnsStaleConcurrentWrite()
    {
        var bob = Factory.CreateUser("bob");
        var input = new { userId = bob, role = "member" };
        var p = await Preview("grant_role", input);

        // Leaves the version alone, so only the role row's key can stop the second grant.
        _otherWriter.Run(() => Factory.SetRoles(bob, Role.Member));

        var e = await Execute("grant_role", input, TokenOf(p));

        _otherWriter.HasRun.ShouldBeTrue();
        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("concurrent_write");
        RolesOf(await GetUser(bob)).ShouldBe(["member"]);
        (await GetUserHistory(bob)).GetArrayLength().ShouldBe(0);
    }

    /// <summary>Three administrators, so no rule warns: both others are needed to keep two.</summary>
    [Fact]
    public async Task Execute_OtherAdminRevokedDuringSave_ReturnsStaleAndKeepsTheAdmin()
    {
        var bob = Factory.CreateUser("bob", Role.Admin);
        var carol = Factory.CreateUser("carol", Role.Admin);
        var input = new { userId = bob, role = "admin" };
        var p = await Preview("revoke_role", input);
        _otherWriter.Run(() =>
        {
            Factory.SetRoles(carol);
            Factory.BumpVersion(carol);
        });

        var e = await Execute("revoke_role", input, TokenOf(p));

        _otherWriter.HasRun.ShouldBeTrue();
        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("concurrent_write");
        RolesOf(await GetUser(bob)).ShouldBe(["admin"]);
    }
}
