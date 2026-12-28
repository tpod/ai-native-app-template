using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

public sealed class DisconnectAgentConnectionTests : AgentTestBase
{
    private const string Action = "disconnect_agent_connection";

    [Fact]
    [Covers(Action, Case.HappyPath)]
    public async Task PreviewAndExecute_Own_RemovesItFromList()
    {
        var (id, _) = await Connect("Laptop");
        var (other, _) = await Connect("Laptop");

        var (p, e) = await PreviewAndExecute(Action, new { connectionId = id });

        p.Body.GetProperty("summary").GetString().ShouldBe("Disconnect agent 'Laptop'. Its token stops working at once.");
        e.ShouldSucceed();
        (await ListOwn()).ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(other);
    }

    [Fact]
    [Covers(Action, "agent_connection.not_found")]
    public async Task Preview_OtherUsersConnection_NeedsUsersManage()
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));
        var (id, _) = await Connect("Laptop");

        SignInAs(Factory.CreateUser("max", Role.Member));
        (await Preview(Action, new { connectionId = id })).ShouldFailWith("agent_connection.not_found", HttpStatusCode.NotFound);

        SignInAs(Factory.AdminId);
        await Disconnect(id);
        (await Preview(Action, new { connectionId = id })).ShouldFailWith("agent_connection.not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PreviewAndExecute_AfterLastDay_StillDisconnects()
    {
        var (id, _) = await Connect("Laptop");
        SetClock("2026-04-01T00:00:00Z");

        await Disconnect(id);

        (await ListOwn()).ShouldBeEmpty();
    }

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_EmptyId_ReturnsFieldError()
        => (await Preview(Action, new { connectionId = Guid.Empty })).ShouldHaveFieldError("connectionId", "connection_id.not_empty");

    [Fact]
    [Covers(Action, Case.Stale)]
    public async Task Execute_DisconnectedSincePreview_ReturnsStaleDomainError()
    {
        var (id, _) = await Connect("Laptop");
        var stale = await Preview(Action, new { connectionId = id });
        await Disconnect(id);

        var e = await Execute(Action, new { connectionId = id }, TokenOf(stale));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }
}
