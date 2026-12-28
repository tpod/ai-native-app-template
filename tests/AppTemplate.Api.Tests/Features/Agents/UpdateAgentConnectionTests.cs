using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

public sealed class UpdateAgentConnectionTests : AgentTestBase
{
    private const string Action = "update_agent_connection";

    [Fact]
    [Covers(Action, Case.HappyPath)]
    public async Task PreviewAndExecute_OtherLimits_ChangesThem()
    {
        var (id, _) = await Connect("Laptop", "settings.read");

        var (p, e) = await PreviewAndExecute(Action, Limits(id, "Desktop", "users.read"));

        p.Body.GetProperty("summary").GetString().ShouldBe("Change agent 'Laptop'.");
        e.ShouldSucceed();
        ResultOf(e).TryGetProperty("token", out _).ShouldBeFalse();
        var listed = (await ListOwn()).ShouldHaveSingleItem();
        listed.GetProperty("name").GetString().ShouldBe("Desktop");
        listed.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()).ShouldBe(["users.read"]);
        listed.GetProperty("lastDay").GetString().ShouldBe(LastDay);
    }

    /// <summary>An administrator too: what someone else's agent may do is for its user to say.</summary>
    [Theory]
    [InlineData(Role.Member)]
    [InlineData(Role.Admin)]
    [Covers(Action, "agent_connection.not_found")]
    public async Task Preview_OtherUsersConnection_ReturnsNotFound(Role role)
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));
        var (id, _) = await Connect("Laptop");
        SignInAs(Factory.CreateUser("other", role));

        (await Preview(Action, Limits(id, "Mine now", "settings.read"))).ShouldFailWith("agent_connection.not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    [Covers(Action, "agent_connection.permission_not_held")]
    public async Task Preview_PermissionUserLost_IsRefused()
    {
        var user = Factory.CreateUser("ada", Role.Admin);
        SignInAs(user);
        var (id, _) = await Connect("Laptop", "users.read");
        Factory.SetRoles(user, Role.Viewer);

        (await Preview(Action, Limits(id, "Renamed", "users.read"))).ShouldFailWith("agent_connection.permission_not_held", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers(Action, "agent_connection.ended")]
    public async Task Preview_AfterLastDay_ReturnsEnded()
    {
        var (id, _) = await Connect("Laptop");
        SetClock("2026-04-01T00:00:00Z");

        (await Preview(Action, Limits(id, "Laptop", "users.read"))).ShouldFailWith("agent_connection.ended", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_InvalidInput_ReturnsFieldErrors()
    {
        var p = await Preview(Action, new { connectionId = Guid.Empty, name = "", permissions = new[] { "Everything" } });

        p.ShouldHaveFieldError("connectionId", "connection_id.not_empty");
        p.ShouldHaveFieldError("name", "agent_name.empty");
        p.ShouldHaveFieldError("permissions", "agent_permissions.malformed");
    }

    [Fact]
    [Covers(Action, Case.Stale)]
    public async Task Execute_ChangedSincePreview_ReturnsStaleVersionChanged()
    {
        var (id, _) = await Connect("Laptop");
        var stale = await Preview(Action, Limits(id, "A", "settings.read"));
        (await PreviewAndExecute(Action, Limits(id, "B", "settings.read"))).execute.ShouldSucceed();

        var e = await Execute(Action, Limits(id, "A", "settings.read"), TokenOf(stale));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }

    private static object Limits(Guid connectionId, string name, params string[] permissions) => new { connectionId, name, permissions };
}
