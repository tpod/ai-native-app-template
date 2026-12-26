using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.OpenApi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Rules;

/// <summary>A broken soft rule warns; a caller overrides it by naming it and giving a reason, and history keeps that.</summary>
public sealed class SoftRuleTests : RuleTestBase
{
    private const string LongText = "a rather long note text";
    private const string LongRule = "note.long_notes_wait";
    private const string AprilRule = "note.april_pause";

    private static readonly DateTimeOffset April = new(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);

    protected override void ConfigureServices(IServiceCollection services)
        => services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(SignNoteIgnoringBlock)));

    [Fact]
    public async Task Preview_BrokenRule_WarnsWithRuleAndSources()
    {
        var id = await CreateNote(LongText);

        var p = await Preview("fixture_sign_note", new { noteId = id });

        p.ShouldSucceed();
        var warning = p.Body.GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem();
        warning.GetProperty("code").GetString().ShouldBe(LongRule);
        warning.GetProperty("message").GetString().ShouldBe($"Note {id} has 23 characters.");
        var rule = warning.GetProperty("rule");
        rule.GetProperty("id").GetString().ShouldBe(LongRule);
        rule.GetProperty("strength").GetString().ShouldBe("soft");
        rule.GetProperty("statement").GetString().ShouldBe("A note over 20 characters is not signed at once.");
        rule.GetProperty("sources").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task PreviewAndExecute_NoBrokenRule_NeedsNoReason()
    {
        var id = await CreateNote("short");

        var (p, e) = await PreviewAndExecute("fixture_sign_note", new { noteId = id });

        p.Body.GetProperty("warnings").GetArrayLength().ShouldBe(0);
        e.ShouldSucceed();
        (await Overrides()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, "important")] // the rule is not named
    [InlineData(true, null)]
    [InlineData(true, "  ")]
    public async Task Execute_RuleOrReasonMissing_IsRefusedAndTheTokenStillWorks(bool named, string? reason)
    {
        var id = await CreateNote(LongText);
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));

        var refused = await Sign(id, token, named ? [LongRule] : null, reason);

        refused.ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);
        RulesOf(refused.Body).ShouldHaveSingleItem().GetProperty("id").GetString().ShouldBe(LongRule);
        refused.Body.GetProperty("suggestion").GetString()!.ShouldContain($"acknowledgedRules: [\"{LongRule}\"]");
        (await Overrides()).ShouldBeEmpty();
        (await Sign(id, token, [LongRule], "important")).ShouldSucceed();
    }

    [Fact]
    public async Task Execute_OneOfTwoRulesNamed_IsRefused()
    {
        var id = await CreateNote(LongText);
        Factory.Time.SetUtcNow(April);
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));

        var refused = await Sign(id, token, [LongRule], "important");

        refused.ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);
        RulesOf(refused.Body).Select(r => r.GetProperty("id").GetString()).ShouldBe([LongRule, AprilRule]);
        (await Sign(id, token, [AprilRule, LongRule], "important")).ShouldSucceed();
    }

    [Fact]
    public async Task Execute_Acknowledged_StoresTheOverrideInHistory()
    {
        var id = await CreateNote(LongText);
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));

        (await Sign(id, token, [LongRule], "agreed by phone")).ShouldSucceed();

        var history = await Query("get_history", new { aggregateType = "Note", aggregateId = id });
        history.Body.GetArrayLength().ShouldBe(2);
        history.Body[0].GetProperty("overriddenRules").GetArrayLength().ShouldBe(0);
        history.Body[1].GetProperty("reason").GetString().ShouldBe("agreed by phone");
        var overridden = history.Body[1].GetProperty("overriddenRules").EnumerateArray().ShouldHaveSingleItem();
        overridden.GetProperty("id").GetString().ShouldBe(LongRule);
        overridden.GetProperty("statement").GetString().ShouldBe("A note over 20 characters is not signed at once.");
        overridden.GetProperty("message").GetString().ShouldBe($"Note {id} has 23 characters.");
        var row = (await Overrides()).ShouldHaveSingleItem();
        row.ExecutionId.ShouldBe(history.Body[1].GetProperty("executionId").GetGuid());
        row.OccurredAt.ShouldBe(Factory.Time.GetUtcNow());
    }

    [Theory]
    [InlineData("\"note.long_notes_wait\"")]
    [InlineData("[1]")]
    public async Task Execute_MalformedAcknowledgement_ReturnsMalformed(string json)
    {
        var id = await CreateNote(LongText);
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));

        var e = await Execute("fixture_sign_note", new { noteId = id, acknowledgedRules = JsonNode.Parse(json) }, token, "important");

        e.ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);
        e.Body.GetProperty("details").GetProperty("path").GetString().ShouldBe("$.acknowledgedRules");
    }

    [Fact]
    public async Task Execute_RuleStartsToWarnAfterPreview_ReturnsStale()
    {
        var id = await CreateNote("short");
        Factory.Time.SetUtcNow(April.AddMinutes(-1));
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));
        Factory.Time.Advance(TimeSpan.FromMinutes(1));

        // Naming the rule does not help: the caller was never shown its warning.
        var e = await Sign(id, token, [AprilRule], "important");

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        e.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBe("changes_differ");
    }

    [Fact]
    public async Task Preview_HardAndSoftBroken_ReturnsOnlyTheHardRule()
    {
        var id = await CreateNote("draft of a rather long note");

        var p = await Preview("fixture_sign_note", new { noteId = id });

        p.ShouldFailWith("rule.blocked", HttpStatusCode.Conflict);
        RulesOf(p.Body).ShouldHaveSingleItem().GetProperty("id").GetString().ShouldBe("note.drafts_stay_open");
    }

    [Fact]
    public async Task RunAsync_InProcess_IsAlwaysRefusedWithRetryAfter()
    {
        var id = await CreateNote("short");
        Factory.Time.SetUtcNow(April);

        var result = await Factory.Services.GetRequiredService<ActionRunner>()
            .RunAsync("fixture_sign_note", new { noteId = id, acknowledgedRules = new[] { AprilRule } }, "nightly job", Ct, Cause.Job("test"));

        var refused = result.AsT1.ShouldBeOfType<RuleAcknowledgementRequired>();
        refused.Findings.ShouldHaveSingleItem().Rule.ShouldBeSameAs(NoteRules.AprilPause);
        refused.RetryAfter.ShouldBe(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero));
        refused.Suggestion.ShouldNotContain("acknowledgedRules");
        (await Query("fixture_get_note", new { noteId = id })).Body.GetProperty("locked").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Execute_OverMcp_OverridesWithTheSameFields()
    {
        var id = await CreateNote(LongText);
        await using var client = await ConnectAsync();
        var preview = await client.CallToolAsync("preview_fixture_sign_note", new Dictionary<string, object?> { ["noteId"] = id }, cancellationToken: Ct);
        var input = new Dictionary<string, object?> { ["noteId"] = id, ["previewToken"] = BodyOf(preview).GetProperty("previewToken").GetString() };

        var refused = await client.CallToolAsync("fixture_sign_note", input, cancellationToken: Ct);
        input["acknowledgedRules"] = new[] { LongRule };
        input["reason"] = "agreed by phone";
        var accepted = await client.CallToolAsync("fixture_sign_note", input, cancellationToken: Ct);

        refused.IsError.ShouldBe(true);
        BodyOf(refused).GetProperty("code").GetString().ShouldBe("rule.acknowledgement_required");
        accepted.IsError.ShouldNotBe(true);
        (await Overrides()).ShouldHaveSingleItem().RuleId.ShouldBe(LongRule);
    }

    [Fact]
    public async Task Execute_Refused_TagsSpanWithRuleId()
    {
        var id = await CreateNote(LongText);
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));

        var e = await Execute("fixture_sign_note", new { noteId = id }, token);

        var span = Factory.Activities.ForTrace(e.TraceId).Where(a => a.DisplayName == "action fixture_sign_note execute").ToList().ShouldHaveSingleItem();
        span.GetTagItem("rule.id").ShouldBe(LongRule);
        span.GetTagItem("action.outcome").ShouldBe("rule.acknowledgement_required");
    }

    /// <summary>An aggregate method that ignores what <c>Enforce</c> returns must not get a hard rule past the pipeline.</summary>
    [Fact]
    public async Task Preview_AggregateChangesDespiteBrokenHardRule_FailsAsUnexpected()
    {
        var id = await CreateNote("draft one");

        (await Preview("fixture_sign_note_ignoring_block", new { noteId = id })).ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);
    }

    /// <summary>Raising an event is an effect too, even when no stored value changes.</summary>
    [Fact]
    public async Task Preview_AggregateOnlyRaisesEventDespiteBrokenHardRule_FailsAsUnexpected()
    {
        var id = await CreateNote("draft one");
        (await PreviewAndExecute("fixture_lock_note", new { noteId = id })).execute.ShouldSucceed();

        (await Preview("fixture_sign_note_ignoring_block", new { noteId = id })).ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task ListTools_OnlySoftGuardedExecute_TakesAcknowledgedRules()
    {
        await using var client = await ConnectAsync();

        var tools = (await client.ListToolsAsync(cancellationToken: Ct)).ToDictionary(t => t.Name, t => t.ProtocolTool);

        var property = Properties(tools["fixture_sign_note"].InputSchema).GetProperty("acknowledgedRules");
        property.GetProperty("type").GetString().ShouldBe("array");
        property.GetProperty("items").GetProperty("type").GetString().ShouldBe("string");
        Properties(tools["preview_fixture_sign_note"].InputSchema).TryGetProperty("acknowledgedRules", out _).ShouldBeFalse();
        Properties(tools["fixture_seal_note"].InputSchema).TryGetProperty("acknowledgedRules", out _).ShouldBeFalse();
        tools["fixture_sign_note"].Description!.ShouldContain("note.long_notes_wait (soft, needs acknowledgedRules and a reason): A note over 20 characters");
        tools["fixture_sign_note"].Description!.ShouldContain("rule.acknowledgement_required");
        tools["preview_fixture_sign_note"].Description!.ShouldNotContain("rule.acknowledgement_required");

        static JsonElement Properties(JsonElement schema) => schema.GetProperty("properties");
    }

    [Fact]
    public async Task OpenApi_SoftGuardedExecute_HasOptionalAcknowledgedRules()
    {
        var doc = await OpenApiDocument.Fetch(Client);

        Envelope("fixture_sign_note")["acknowledgedRules"]!["type"]!.GetValue<string>().ShouldBe("array");
        Envelope("fixture_seal_note")["acknowledgedRules"].ShouldBeNull();
        doc["paths"]!["/api/actions/fixture_sign_note"]!["post"]!["responses"]!["409"]!["description"]!.GetValue<string>().ShouldContain("rule.acknowledgement_required");

        JsonNode Envelope(string action)
            => doc["paths"]![$"/api/actions/{action}"]!["post"]!["requestBody"]!["content"]!["application/json"]!["schema"]!["allOf"]!.AsArray()
                .Single(s => s!["properties"]?["previewToken"] is not null)!["properties"]!;
    }

    private Task<ApiResponse> Sign(string noteId, string token, string[]? acknowledgedRules, string? reason)
        => Execute("fixture_sign_note", new { noteId, acknowledgedRules }, token, reason);

    private async Task<List<RuleOverride>> Overrides()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().RuleOverrides.AsNoTracking().ToListAsync(Ct);
    }
}
