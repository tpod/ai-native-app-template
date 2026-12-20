using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Rules;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Rules;

/// <summary>check_rules answers from the same aggregate check that the action enforces.</summary>
public sealed class CheckRulesTests : RuleTestBase
{
    protected override void ConfigureServices(IServiceCollection services) => GroupedNoteFixture.Register(services);

    [Fact]
    [Covers("check_rules", Case.HappyPath)]
    public async Task Query_DraftNote_ReportsEachRuleOfEachAction()
    {
        var id = await CreateNote("draft of a rather long note");

        var q = await Check(id);

        q.ShouldSucceed();
        q.Body.GetProperty("checkedAt").GetDateTimeOffset().ShouldBe(Factory.Time.GetUtcNow());
        StatesOf(q, "fixture_seal_note").ShouldBe(
            ["note.drafts_stay_open broken", "note.february_freeze not_in_force", "note.reserved_label depends_on_input"]);
        StatesOf(q, "fixture_sign_note").ShouldBe(
            ["note.drafts_stay_open broken", "note.long_notes_wait broken", "note.april_pause not_in_force"]);
        var broken = RulesOf(q, "fixture_seal_note")[0];
        broken.GetProperty("strength").GetString().ShouldBe("hard");
        broken.GetProperty("statement").GetString().ShouldBe("A draft note is never sealed.");
        broken.GetProperty("message").GetString().ShouldBe($"Note {id} is a draft.");
        broken.GetProperty("suggestion").GetString().ShouldBe("Edit the text first.");
        broken.GetProperty("sources").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Query_RuleNotBroken_HasNoMessage()
    {
        var id = await CreateNote("final");

        var q = await Check(id);

        var ok = RulesOf(q, "fixture_seal_note")[0];
        ok.GetProperty("state").GetString().ShouldBe("ok");
        ok.GetProperty("message").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_TimeLimitedRule_HasRetryAfter()
    {
        var id = await CreateNote("final");
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 2, 10, 0, 0, 0, TimeSpan.Zero));

        var q = await Check(id);

        var freeze = RulesOf(q, "fixture_seal_note")[1];
        freeze.GetProperty("state").GetString().ShouldBe("broken");
        freeze.GetProperty("retryAfter").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    [Covers("check_rules", "rule.subject_not_found")]
    public async Task Query_UnknownId_ReturnsNotFound()
        => (await Check(Guid.NewGuid().ToString())).ShouldFailWith("rule.subject_not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("check_rules", "history.unknown_aggregate_type")]
    public async Task Query_UnknownType_ReturnsUnknownAggregateType()
        => (await Query("check_rules", new { aggregateType = "Invoice", aggregateId = Guid.NewGuid() }))
            .ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);

    [Theory]
    [Covers("check_rules", "auth.forbidden")]
    [InlineData("Note", "notes.read")]
    [InlineData("USER", "users.read")]
    public async Task Query_TypeCallerMayNotRead_ReturnsForbidden(string aggregateType, string permission)
    {
        var id = await CreateNote("final");
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        var q = await Query("check_rules", new { aggregateType, aggregateId = id });

        q.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        q.Body.GetProperty("details").GetProperty("permission").GetString().ShouldBe(permission);
    }

    [Fact]
    public async Task Query_TypeWithoutRules_ReturnsNoActions()
    {
        var q = await Query("check_rules", new { aggregateType = "webhooksubscription", aggregateId = Guid.NewGuid() });

        q.ShouldSucceed();
        q.Body.GetProperty("actions").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("check_rules", "auth.record_forbidden")]
    public async Task Query_OtherGroupsRecord_ReturnsRecordForbidden()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Factory.Services.GetRequiredService<TestAccessGroups>().Set(bob, "team:b");
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text = "x", group = "team:a" });
        e.ShouldSucceed();
        SignInAs(bob);

        var q = await Query("check_rules", new { aggregateType = "GroupedNote", aggregateId = IdFromChanges(p, "GroupedNote") });

        q.ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    private Task<ApiResponse> Check(string id) => Query("check_rules", new { aggregateType = "Note", aggregateId = id });

    private static List<JsonElement> RulesOf(ApiResponse q, string action)
        => [.. q.Body.GetProperty("actions").EnumerateArray().Single(a => a.GetProperty("action").GetString() == action).GetProperty("rules").EnumerateArray()];

    private static IEnumerable<string> StatesOf(ApiResponse q, string action)
        => RulesOf(q, action).Select(r => $"{r.GetProperty("id").GetString()} {r.GetProperty("state").GetString()}");
}
