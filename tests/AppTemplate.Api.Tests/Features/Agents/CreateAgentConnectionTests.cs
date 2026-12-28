using System.Net;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

public sealed class CreateAgentConnectionTests : AgentTestBase
{
    private const string Action = "create_agent_connection";

    [Fact]
    [Covers(Action, Case.HappyPath)]
    public async Task PreviewAndExecute_Member_ConnectsForThemselves()
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));

        var (p, e) = await PreviewAndExecute(Action, Input(" Laptop ", LastDay, "settings.read", "history.read"));

        p.Body.GetProperty("summary").GetString().ShouldBe("Connect agent 'Laptop' until 2026-03-31 with history.read, settings.read.");
        e.ShouldSucceed();
        var listed = (await ListOwn()).ShouldHaveSingleItem();
        listed.GetProperty("id").GetGuid().ShouldBe(ResultOf(e).GetProperty("id").GetGuid());
        listed.GetProperty("name").GetString().ShouldBe("Laptop");
    }

    [Fact]
    public async Task Execute_Token_IsReturnedOnlyThere()
    {
        var (p, e) = await PreviewAndExecute(Action, Input());

        var token = ResultOf(e).GetProperty("token").GetString();
        var tokens = Factory.Services.GetRequiredService<AgentTokens>();
        tokens.TryRead(token, out var id).ShouldBeTrue();
        id.Value.ShouldBe(ResultOf(e).GetProperty("id").GetGuid());
        p.Body.GetRawText().ShouldNotContain(AgentTokens.Prefix);
        e.Body.GetProperty("changes").GetRawText().ShouldNotContain(AgentTokens.Prefix);
        var payload = await WithDb(db => db.History.Select(h => h.Payload).SingleAsync(Ct));
        payload.ShouldContain("Laptop");
        payload.ShouldNotContain(AgentTokens.Prefix);
    }

    [Fact]
    public async Task Preview_LastUsed_IsNotShown()
    {
        var p = await Preview(Action, Input());

        var fields = p.Body.GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("field").GetString()).ToList();
        fields.ShouldContain("permissions");
        fields.ShouldNotContain("lastUsedAt");
    }

    /// <summary>As every other answer writes a day: 03/04/2026 would be another day to half of the readers.</summary>
    [Fact]
    public async Task Preview_LastDay_IsIsoDate()
    {
        var p = await Preview(Action, Input());

        var change = p.Body.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == "lastDay");
        change.GetProperty("after").GetString().ShouldBe(LastDay);
    }

    [Fact]
    public async Task Create_TwoWithSameName_ListsBoth()
    {
        var (first, firstToken) = await Connect("Laptop");
        var (second, secondToken) = await Connect("Laptop");

        (await ListOwn()).Select(a => a.GetProperty("id").GetGuid()).ShouldBe([first, second], ignoreOrder: true);
        firstToken.ShouldNotBe(secondToken);
    }

    [Fact]
    [Covers(Action, "agent_connection.permission_not_held")]
    public async Task Preview_PermissionOfOthers_NamesIt()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        var p = await Preview(Action, Input("Laptop", LastDay, "settings.read", "users.manage"));

        p.ShouldFailWith("agent_connection.permission_not_held", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("permissions").EnumerateArray().Select(e => e.GetString()).ShouldBe(["users.manage"]);
    }

    /// <summary>Even an administrator cannot hand an agent the right to connect agents: only people use it.</summary>
    [Fact]
    [Covers(Action, "agent_connection.permission_not_held")]
    public async Task Preview_PermissionOnlyPeopleUse_IsRefused()
        => (await Preview(Action, Input("Laptop", LastDay, "agents.connect")))
            .ShouldFailWith("agent_connection.permission_not_held", HttpStatusCode.Conflict);

    [Fact]
    [Covers(Action, "agent_connection.end_out_of_range")]
    public async Task Preview_MoreThanAYearAhead_ReturnsOutOfRange()
    {
        var p = await Preview(Action, Input("Laptop", "2027-01-02"));

        p.ShouldFailWith("agent_connection.end_out_of_range", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("latest").GetString().ShouldBe("2027-01-01");
    }

    [Fact]
    [Covers(Action, "validation.failed")]
    public async Task Preview_InvalidInput_ReturnsFieldErrors()
    {
        var p = await Preview(Action, new { name = " ", permissions = Array.Empty<string>(), lastDay = LastDay });

        p.ShouldHaveFieldError("name", "agent_name.empty");
        p.ShouldHaveFieldError("permissions", "agent_permissions.empty");
    }

    [Fact]
    [Covers(Action, Case.Stale)]
    public async Task Execute_LastDayPassedSincePreview_ReturnsStaleDomainError()
    {
        SetClock("2026-01-01T23:58:00Z");
        var p = await Preview(Action, Input("Laptop", "2026-01-01"));
        p.ShouldSucceed();
        SetClock("2026-01-02T00:01:00Z");

        var e = await Execute(Action, Input("Laptop", "2026-01-01"), TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }

    /// <summary>The feature is off until the operator sets a key.</summary>
    [Fact]
    [Covers(Action, "agent_connection.disabled")]
    public async Task Preview_NoSigningKey_ReturnsDisabled()
    {
        Factory.Services.GetRequiredService<IOptions<AgentOptions>>().Value.SigningKey = "";

        (await Preview(Action, Input())).ShouldFailWith("agent_connection.disabled", HttpStatusCode.Conflict);
    }
}
