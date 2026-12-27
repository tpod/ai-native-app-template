using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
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
        rule.GetProperty("topic").GetProperty("id").GetString().ShouldBe("notes");
        rule.GetProperty("topic").GetProperty("label").GetString().ShouldBe("Notes");
        rule.GetProperty("concernsMe").GetBoolean().ShouldBeTrue();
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
    public async Task Query_Topic_KeepsOnlyThatTopic()
    {
        var q = await Query("list_rules", new { topic = "users" });

        q.ShouldSucceed();
        Ids(q).ShouldBe(UserRuleIds);
    }

    [Fact]
    [Covers("list_rules", "validation.failed")]
    public async Task Query_UnknownTopic_ListsTheTopics()
    {
        var q = await Query("list_rules", new { topic = "user" });

        q.ShouldHaveFieldError("topic", "topic.unknown");
        q.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("suggestion").GetString()!.ShouldContain("users");
    }

    [Fact]
    public async Task Query_Strength_KeepsOnlySoft()
    {
        var q = await Query("list_rules", new { topic = "users", strength = "soft" });

        q.ShouldSucceed();
        Ids(q).ShouldBe(["user.own_admin_role", "user.two_admins"]);
    }

    /// <summary>note.drafts_stay_open is law; the industry code beside it is background only.</summary>
    [Fact]
    public async Task Query_SourceType_LooksAtBindingSourcesOnly()
    {
        var law = await Query("list_rules", new { topic = "notes", sourceType = "law" });
        var code = await Query("list_rules", new { topic = "notes", sourceType = "industry_code" });

        law.ShouldSucceed();
        Ids(law).ShouldBe(["note.drafts_stay_open"]);
        code.ShouldSucceed();
        Ids(code).ShouldBeEmpty();
    }

    [Fact]
    public async Task Query_ConcernsMe_FollowsTheCallersPermissions()
    {
        var admin = await Query("list_rules", new { topic = "users", concernsMe = true });
        SignInAs(Factory.CreateUser("vera", Role.Viewer));
        var mine = await Query("list_rules", new { topic = "users", concernsMe = true });
        var others = await Query("list_rules", new { topic = "users", concernsMe = false });

        Ids(admin).ShouldBe(UserRuleIds);
        mine.ShouldSucceed();
        Ids(mine).ShouldBeEmpty();
        Ids(others).ShouldBe(UserRuleIds);
        others.Body.EnumerateArray().ShouldAllBe(r => !r.GetProperty("concernsMe").GetBoolean());
    }

    private static readonly string[] UserRuleIds = ["user.admin_by_admin", "user.no_self_grant", "user.own_admin_role", "user.two_admins"];

    private static List<string?> Ids(ApiResponse q) => [.. q.Body.EnumerateArray().Select(r => r.GetProperty("id").GetString())];

    [Fact]
    public async Task List_OpenTasksLimit_ShowsValueInForce()
    {
        var q = await Query("list_rules", new { action = "add_task" });

        var rule = q.Body.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "project.open_tasks_limit");
        rule.GetProperty("statement").GetString().ShouldBe("A project has at most 10 open tasks.");
        rule.GetProperty("settings").EnumerateArray().ShouldHaveSingleItem().GetProperty("value").GetString().ShouldBe("10");
    }
}
