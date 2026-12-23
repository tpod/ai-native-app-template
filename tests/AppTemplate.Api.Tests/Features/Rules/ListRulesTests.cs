using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Rules;

public sealed class ListRulesTests : ApiTestBase
{
    [Fact]
    [Covers("list_rules", Case.HappyPath)]
    public async Task Query_FixtureRules_ListsRuleWithSourcesAndActions()
    {
        var q = await Query("list_rules", new { action = "fixture_seal_note" });

        q.ShouldSucceed();
        q.Body.EnumerateArray().Select(r => r.GetProperty("id").GetString())
            .ShouldBe(["note.drafts_stay_open", "note.february_freeze", "note.reserved_label"]);
        var rule = q.Body[0];
        rule.GetProperty("strength").GetString().ShouldBe("hard");
        rule.GetProperty("statement").GetString().ShouldBe("A draft note is never sealed.");
        rule.GetProperty("owner").GetString().ShouldBe("Test office");
        rule.GetProperty("sources").GetArrayLength().ShouldBe(2);
        rule.GetProperty("actions").EnumerateArray().Select(a => a.GetString()).ShouldBe(["fixture_seal_note", "fixture_sign_note"]);
        rule.GetProperty("inForce").GetBoolean().ShouldBeTrue();
        q.Body[1].GetProperty("inForce").GetBoolean().ShouldBeFalse();
    }

    [Theory]
    [InlineData("DRAFT", "note.drafts_stay_open")] // statement and id
    [InlineData("notes act", "note.drafts_stay_open")] // source reference
    [InlineData("decision 8", "note.february_freeze")]
    public async Task Query_Search_MatchesStatementIdAndSource(string search, string expected)
    {
        var q = await Query("list_rules", new { search });

        q.ShouldSucceed();
        q.Body.EnumerateArray().Select(r => r.GetProperty("id").GetString()).ShouldBe([expected]);
    }

    [Fact]
    public async Task Query_UnknownAction_ReturnsEmptyList()
    {
        var q = await Query("list_rules", new { action = "no_such_action" });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task List_OpenTasksLimit_ShowsValueInForce()
    {
        var q = await Query("list_rules", new { action = "add_task" });

        var rule = q.Body.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "project.open_tasks_limit");
        rule.GetProperty("statement").GetString().ShouldBe("A project has at most 10 open tasks.");
        rule.GetProperty("settings").EnumerateArray().ShouldHaveSingleItem().GetProperty("value").GetString().ShouldBe("10");
    }
}
