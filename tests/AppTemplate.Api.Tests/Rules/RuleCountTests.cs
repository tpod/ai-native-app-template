using System.Net;
using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Rules;

/// <summary>Refusals are counted per rule, action, channel and UTC day, and list_rules shows the last 30 days.</summary>
public sealed class RuleCountTests : RuleTestBase
{
    private const string DraftRule = "note.drafts_stay_open";

    [Fact]
    public async Task Preview_Blocked_CountsPerActionAndChannel()
    {
        var id = await CreateNote("draft one");
        await using var client = await ConnectAsync();

        await Preview("fixture_seal_note", new { noteId = id });
        await Preview("fixture_seal_note", new { noteId = id });
        await client.CallToolAsync("preview_fixture_seal_note", new Dictionary<string, object?> { ["noteId"] = id }, cancellationToken: Ct);
        await RunInProcess("fixture_seal_note", id);
        await Preview("fixture_sign_note", new { noteId = id });

        (await RefusalsOf(DraftRule)).ShouldBe(
            ["fixture_seal_note http 2", "fixture_seal_note in_process 1", "fixture_seal_note mcp 1", "fixture_sign_note http 1"], ignoreOrder: true);
    }

    [Fact]
    public async Task Execute_RuleComesIntoForceAfterPreview_IsCounted()
    {
        var id = await CreateNote("final");
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 1, 31, 23, 59, 0, TimeSpan.Zero));
        var token = TokenOf(await Preview("fixture_seal_note", new { noteId = id }));
        Factory.Time.Advance(TimeSpan.FromMinutes(1));

        (await Execute("fixture_seal_note", new { noteId = id }, token)).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);

        (await RefusalsOf("note.february_freeze")).ShouldBe(["fixture_seal_note http 1"]);
    }

    /// <summary>In-process code cannot override a soft rule, so that is a refusal; a person who forgot the reason just adds it.</summary>
    [Fact]
    public async Task Execute_SoftRuleNotAcknowledged_CountsOnlyInProcess()
    {
        var id = await CreateNote("a rather long note text");
        var token = TokenOf(await Preview("fixture_sign_note", new { noteId = id }));

        await Execute("fixture_sign_note", new { noteId = id }, token);
        await RunInProcess("fixture_sign_note", id);

        (await RefusalsOf("note.long_notes_wait")).ShouldBe(["fixture_sign_note in_process 1"]);
    }

    [Fact]
    public async Task Execute_Overridden_IsCountedAsOverride()
    {
        var id = await CreateNote("a rather long note text");
        var input = new { noteId = id, acknowledgedRules = new[] { "note.long_notes_wait" } };
        (await Execute("fixture_sign_note", input, TokenOf(await Preview("fixture_sign_note", input)), "important")).ShouldSucceed();

        (await RuleOf("note.long_notes_wait")).GetProperty("overrides").GetInt32().ShouldBe(1);
        (await RuleOf(DraftRule)).GetProperty("overrides").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task ListRules_OlderThan30Days_IsLeftOut()
    {
        var draft = await CreateNote("draft one");
        var longNote = await CreateNote("a rather long note text");
        var input = new { noteId = longNote, acknowledgedRules = new[] { "note.long_notes_wait" } };
        await Preview("fixture_seal_note", new { noteId = draft });
        (await Execute("fixture_sign_note", input, TokenOf(await Preview("fixture_sign_note", input)), "important")).ShouldSucceed();

        Factory.Time.Advance(TimeSpan.FromDays(29));
        (await RefusalsOf(DraftRule)).Count.ShouldBe(1);
        (await RuleOf("note.long_notes_wait")).GetProperty("overrides").GetInt32().ShouldBe(1);

        Factory.Time.Advance(TimeSpan.FromDays(1));
        (await RefusalsOf(DraftRule)).ShouldBeEmpty();
        (await RuleOf("note.long_notes_wait")).GetProperty("overrides").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Query_CheckRules_IsNotCounted()
    {
        var id = await CreateNote("draft one");

        (await Query("check_rules", new { aggregateType = "Note", aggregateId = id })).ShouldSucceed();

        (await RefusalsOf(DraftRule)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_CounterFails_ReturnsTheSameBlock()
    {
        var id = await CreateNote("draft one");
        using (var scope = Factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlAsync($"""DROP TABLE "RuleRefusals" """, Ct);
        }

        (await Preview("fixture_seal_note", new { noteId = id })).ShouldFailWith("rule.blocked", HttpStatusCode.Conflict);
    }

    private Task RunInProcess(string action, string id)
        => Factory.Services.GetRequiredService<ActionRunner>().RunAsync(action, new { noteId = id }, "nightly job", Ct);

    private async Task<JsonElement> RuleOf(string id)
    {
        var q = await Query("list_rules", new { search = id });
        q.ShouldSucceed();
        return q.Body.EnumerateArray().ToList().ShouldHaveSingleItem();
    }

    private async Task<List<string>> RefusalsOf(string id)
        => [.. (await RuleOf(id)).GetProperty("refusals").EnumerateArray()
            .Select(r => $"{r.GetProperty("action").GetString()} {r.GetProperty("channel").GetString()} {r.GetProperty("count").GetInt32()}")];
}
