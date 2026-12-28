using System.Security.Claims;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>What the app takes from a signed-in principal: a user id and scopes, nothing else.</summary>
public sealed class CallerIdentityTests
{
    private static readonly UserId Alice = UserId.From(Guid.NewGuid());

    [Fact]
    public void From_Session_HasBothScopes()
    {
        var identity = CallerIdentity.From(AppPrincipal.ForSession(Alice)).ShouldNotBeNull();

        identity.UserId.ShouldBe(Alice);
        identity.Scopes.ShouldBe([AppScopes.Read, AppScopes.Write], ignoreOrder: true);
    }

    [Fact]
    public void From_OtherSchemeWithoutScopeClaim_HasNoScopes()
    {
        var identity = CallerIdentity.From(AppPrincipal.Create(Alice, [], "Bearer")).ShouldNotBeNull();

        identity.Scopes.ShouldBeEmpty();
    }

    [Fact]
    public void From_OtherSchemeWithReadScope_HasOnlyRead()
    {
        var identity = CallerIdentity.From(AppPrincipal.Create(Alice, [AppScopes.Read], "Bearer")).ShouldNotBeNull();

        identity.UserId.ShouldBe(Alice);
        identity.Scopes.ShouldBe([AppScopes.Read]);
    }

    [Fact]
    public void From_Anonymous_IsNull()
    {
        CallerIdentity.From(null).ShouldBeNull();
        CallerIdentity.From(new ClaimsPrincipal(new ClaimsIdentity())).ShouldBeNull();
    }

    [Fact]
    public void From_Agent_HasItsConnection()
    {
        var connection = AgentConnectionId.From(Guid.NewGuid());

        var identity = CallerIdentity.From(AppPrincipal.ForAgent(Alice, connection)).ShouldNotBeNull();

        identity.UserId.ShouldBe(Alice);
        identity.AgentConnectionId.ShouldBe(connection);
    }

    /// <summary>Ignoring the claim would give the agent everything its user may do.</summary>
    [Fact]
    public void From_MalformedAgentConnection_IsNull()
    {
        var connection = AgentConnectionId.From(Guid.NewGuid());
        var agent = AppPrincipal.ForAgent(Alice, connection);
        var claim = agent.Claims.Single(c => c.Value == connection.Value.ToString());

        var forged = new ClaimsPrincipal(new ClaimsIdentity(
            [.. agent.Claims.Where(c => c != claim), new Claim(claim.Type, "not-a-guid")], agent.Identity!.AuthenticationType));

        CallerIdentity.From(forged).ShouldBeNull();
    }

    [Fact]
    public void From_MalformedUserId_IsNull()
    {
        var session = AppPrincipal.ForSession(Alice);
        var claimType = session.Claims.ShouldHaveSingleItem().Type;

        var forged = new ClaimsPrincipal(new ClaimsIdentity([new Claim(claimType, "not-a-guid")], AuthSetup.CookieScheme));

        CallerIdentity.From(forged).ShouldBeNull();
    }
}
