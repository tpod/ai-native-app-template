using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Rules;

/// <summary>A broken hard rule blocks every caller the same way, with the rule and its source.</summary>
public sealed class HardRuleTests : RuleTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
        => services.Configure<ActionRegistryOptions>(o => o.Types.Add(typeof(SealNoteUndeclared)));

    [Fact]
    public async Task Preview_BrokenRule_ReturnsRuleWithSources()
    {
        var id = await CreateNote("draft one");

        var p = await Preview("fixture_seal_note", new { noteId = id });

        p.ShouldFailWith("rule.blocked", HttpStatusCode.Conflict);
        p.Body.GetProperty("detail").GetString().ShouldBe($"Note {id} is a draft.");
        p.Body.GetProperty("suggestion").GetString().ShouldBe("Edit the text first.");
        p.Body.GetProperty("details").GetProperty("retryAfter").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        var rule = RulesOf(p.Body).ShouldHaveSingleItem();
        rule.GetProperty("id").GetString().ShouldBe("note.drafts_stay_open");
        rule.GetProperty("strength").GetString().ShouldBe("hard");
        rule.GetProperty("statement").GetString().ShouldBe("A draft note is never sealed.");
        rule.GetProperty("owner").GetString().ShouldBe("Test office");
        var sources = rule.GetProperty("sources");
        sources.GetArrayLength().ShouldBe(2);
        sources[0].GetProperty("type").GetString().ShouldBe("law");
        sources[0].GetProperty("weight").GetString().ShouldBe("binding");
        sources[0].GetProperty("link").GetString().ShouldBe("https://example.com/notes-act#4");
        sources[0].GetProperty("establishes").GetString().ShouldBe("The whole rule");
    }

    [Fact]
    public async Task Preview_TwoBrokenRules_ReturnsBoth()
    {
        var id = await CreateNote("draft one");

        var p = await Preview("fixture_seal_note", new { noteId = id, label = NoteRules.ReservedLabel });

        p.ShouldFailWith("rule.blocked", HttpStatusCode.Conflict);
        RulesOf(p.Body).Select(r => r.GetProperty("id").GetString()).ShouldBe(["note.drafts_stay_open", "note.reserved_label"]);
    }

    [Fact]
    public async Task PreviewAndExecute_NoBrokenRule_Succeeds()
    {
        var id = await CreateNote("final text");

        (await PreviewAndExecute("fixture_seal_note", new { noteId = id, label = "archive" })).execute.ShouldSucceed();

        (await Query("fixture_get_note", new { noteId = id })).Body.GetProperty("locked").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Preview_OverMcp_ReturnsSameRule()
    {
        var id = await CreateNote("draft one");
        await using var client = await ConnectAsync();

        var result = await client.CallToolAsync("preview_fixture_seal_note", new Dictionary<string, object?> { ["noteId"] = id }, cancellationToken: Ct);

        result.IsError.ShouldBe(true);
        var problem = BodyOf(result);
        problem.GetProperty("code").GetString().ShouldBe("rule.blocked");
        RulesOf(problem).ShouldHaveSingleItem().GetProperty("id").GetString().ShouldBe("note.drafts_stay_open");
    }

    [Fact]
    public async Task RunAsync_InProcess_ReturnsRuleBlockedWithRetryAfter()
    {
        var id = await CreateNote("final text");
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 2, 10, 0, 0, 0, TimeSpan.Zero));

        var result = await Factory.Services.GetRequiredService<ActionRunner>().RunAsync("fixture_seal_note", new { noteId = id }, "nightly job", Ct, Cause.Job("test"));

        var blocked = result.AsT1.ShouldBeOfType<RuleBlocked>();
        blocked.Findings.ShouldHaveSingleItem().Rule.ShouldBeSameAs(NoteRules.FebruaryFreeze);
        blocked.RetryAfter.ShouldBe(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Execute_RuleComesIntoForceAfterPreview_ReturnsStaleWithRuleAsCause()
    {
        var id = await CreateNote("final text");
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 1, 31, 23, 59, 0, TimeSpan.Zero));
        var p = await Preview("fixture_seal_note", new { noteId = id });
        p.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromMinutes(1));

        var e = await Execute("fixture_seal_note", new { noteId = id }, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        var details = e.Body.GetProperty("details");
        details.GetProperty("reason").GetString().ShouldBe("domain_error");
        details.GetProperty("cause").GetProperty("code").GetString().ShouldBe("rule.blocked");
        RulesOf(details.GetProperty("cause")).ShouldHaveSingleItem().GetProperty("id").GetString().ShouldBe("note.february_freeze");
        (await Rows()).ShouldAllBe(r => r.Action == "fixture_create_note");
    }

    [Fact]
    public async Task Preview_BrokenRule_TagsSpanWithRuleId()
    {
        var id = await CreateNote("draft one");

        var p = await Preview("fixture_seal_note", new { noteId = id });

        var span = Factory.Activities.ForTrace(p.TraceId).Where(a => a.DisplayName == "action fixture_seal_note preview").ToList().ShouldHaveSingleItem();
        span.GetTagItem("rule.id").ShouldBe("note.drafts_stay_open");
        span.GetTagItem("action.outcome").ShouldBe("rule.blocked");
    }

    [Theory]
    [InlineData("final text")] // an undeclared rule is a bug even while nobody breaks it
    [InlineData("draft one")]
    public async Task Preview_RuleTheActionDoesNotDeclare_FailsAsUnexpected(string text)
    {
        var id = await CreateNote(text);

        (await Preview("fixture_seal_note_undeclared", new { noteId = id })).ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task ListTools_GuardedAction_DescribesItsRules()
    {
        await using var client = await ConnectAsync();

        var tool = (await client.ListToolsAsync(cancellationToken: Ct)).Single(t => t.Name == "preview_fixture_seal_note");

        tool.Description.ShouldContain("note.drafts_stay_open (hard, blocks): A draft note is never sealed.");
        tool.Description.ShouldContain("rule.blocked");
    }

    private async Task<List<HistoryEntry>> Rows()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking().ToListAsync(Ct);
    }
}
