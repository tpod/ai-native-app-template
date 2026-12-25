using System.Net;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Rules;

/// <summary>A rule whose number is a setting: its statement shows the value the call read.</summary>
public sealed class SettingRuleTests : RuleTestBase
{
    private const string Rule = "note.length_limit";

    protected override void ConfigureServices(IServiceCollection services) => SettingRuleNoteFixture.Register(services);

    [Fact]
    public async Task Preview_LongNote_WarnsWithRenderedStatement()
    {
        var id = await CreateNote("fifteen chars!!");

        var preview = await Preview("fixture_sign_note_within_limit", new { noteId = id });

        preview.ShouldSucceed();
        var warning = preview.Body.GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem();
        warning.GetProperty("rule").GetProperty("statement").GetString().ShouldBe("A note over 10 characters waits for a second look.");
    }

    [Fact]
    public async Task Preview_FindingWithoutSettingValue_IsInternalUnexpected()
    {
        var id = await CreateNote("fifteen chars!!");

        var preview = await Preview("fixture_sign_note_within_limit", new { noteId = id, omitSetting = true });

        preview.ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task Execute_Acknowledged_StoresRenderedStatementInHistory()
    {
        var id = await CreateNote("fifteen chars!!");
        var token = TokenOf(await Preview("fixture_sign_note_within_limit", new { noteId = id }));

        (await Execute("fixture_sign_note_within_limit", new { noteId = id, acknowledgedRules = new[] { Rule } }, token, "checked")).ShouldSucceed();

        var history = await Query("get_history", new { aggregateType = "Note", aggregateId = id });
        history.Body[1].GetProperty("overriddenRules").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("statement").GetString().ShouldBe("A note over 10 characters waits for a second look.");
    }

    [Fact]
    public async Task ListRules_RuleWithSetting_RendersValueInForce()
    {
        var q = await Query("list_rules", new { action = "fixture_sign_note_within_limit" });

        var rule = q.Body.EnumerateArray().ShouldHaveSingleItem();
        rule.GetProperty("statement").GetString().ShouldBe("A note over 10 characters waits for a second look.");
        var setting = rule.GetProperty("settings").EnumerateArray().ShouldHaveSingleItem();
        setting.GetProperty("name").GetString().ShouldBe("test.limit");
        setting.GetProperty("value").GetString().ShouldBe("10");
        setting.GetProperty("level").GetString().ShouldBe("standard");
    }
}
