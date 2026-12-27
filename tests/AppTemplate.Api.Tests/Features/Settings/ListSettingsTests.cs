using System.Text.Json;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class ListSettingsTests : SettingTestBase
{
    private DateTimeOffset Now => Factory.Time.GetUtcNow();

    private async Task<IReadOnlyDictionary<string, JsonElement>> SettingsIn(object input)
    {
        var list = await Query("list_settings", input);
        list.ShouldSucceed();
        return list.Body.EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!);
    }

    private async Task<JsonElement> LimitIn(object input) => (await SettingsIn(input))["test.limit"];

    private async Task<IReadOnlyList<string>> NamesIn(object input) => [.. (await SettingsIn(input)).Keys.Order(StringComparer.Ordinal)];

    private static (bool Standard, bool? Scope) CanChange(JsonElement setting)
    {
        var canChange = setting.GetProperty("canChange");
        var scope = canChange.GetProperty("scope");
        return (canChange.GetProperty("standard").GetBoolean(), scope.ValueKind == JsonValueKind.Null ? null : scope.GetBoolean());
    }

    [Fact]
    [Covers("list_settings", Case.HappyPath)]
    public async Task List_Declared_ReturnsValueRangeAndRule()
    {
        var list = await Query("list_settings", new { });

        list.ShouldSucceed();
        // The app's own settings are in the list too, whichever there are.
        var names = list.Body.EnumerateArray().Select(s => s.GetProperty("name").GetString()!).ToList();
        names.ShouldBeInOrder(SortDirection.Ascending, StringComparer.Ordinal);
        names.Where(n => n.StartsWith("test.", StringComparison.Ordinal)).ShouldBe(["test.fee", "test.limit", "test.window"]);
        var limit = await LimitIn(new { });
        limit.GetProperty("label").GetString().ShouldBe("Test limit");
        limit.GetProperty("type").GetString().ShouldBe("int");
        limit.GetProperty("levels").EnumerateArray().Select(l => l.GetString()).ShouldBe(["standard", "team"]);
        limit.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("10");
        limit.GetProperty("inForce").GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        limit.GetProperty("min").GetProperty("reason").GetString().ShouldBe("Room for one.");
        limit.GetProperty("max").GetProperty("value").GetString().ShouldBe("50");
        limit.GetProperty("max").GetProperty("ruleId").GetString().ShouldBe("test.cap");
        limit.GetProperty("topic").GetProperty("id").GetString().ShouldBe("test");
        CanChange(limit).ShouldBe((true, null));
    }

    [Fact]
    public async Task List_Topic_KeepsOnlyThatTopic()
        => (await NamesIn(new { topic = "test" })).ShouldBe(["test.fee", "test.limit", "test.window"]);

    [Fact]
    public async Task List_UnknownTopic_ListsTheTopics()
    {
        var list = await Query("list_settings", new { topic = "tests" });

        list.ShouldHaveFieldError("topic", "topic.unknown");
        list.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("suggestion").GetString()!.ShouldContain("test, users");
    }

    [Fact]
    public async Task List_TopicOfRulesOnly_IsEmpty()
        => (await NamesIn(new { topic = "users" })).ShouldBeEmpty();

    [Fact]
    public async Task List_MemberWithOwnTeam_CanChangeScopeOnly()
    {
        SignInAsMember(ownTeam: true);

        var settings = await SettingsIn(new { level = "team", scopeId = TeamId });

        CanChange(settings["test.limit"]).ShouldBe((false, true));
        CanChange(settings["test.fee"]).ShouldBe((false, false));
        CanChange(settings["test.window"]).ShouldBe((false, null));
    }

    [Fact]
    public async Task List_MemberWithOtherTeam_CannotChangeScope()
    {
        SignInAsMember(ownTeam: false);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));

        var limit = await LimitIn(new { level = "team", scopeId = TeamId });

        CanChange(limit).ShouldBe((false, false));
        limit.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("3");
    }

    [Fact]
    public async Task List_HiddenTeam_SaysNothingAboutItsScope()
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));
        Teams.Changeable.Add(TeamId);

        CanChange(await LimitIn(new { level = "team", scopeId = TeamId })).ShouldBe((false, null));
    }

    [Fact]
    public async Task List_CanChange_FiltersBothWays()
    {
        SignInAsMember(ownTeam: true);

        (await NamesIn(new { topic = "test", level = "team", scopeId = TeamId, canChange = true })).ShouldBe(["test.limit"]);
        (await NamesIn(new { topic = "test", level = "team", scopeId = TeamId, canChange = false })).ShouldBe(["test.fee", "test.window"]);
    }

    [Fact]
    public async Task List_WithoutSettingsChange_CanChangeNothing()
    {
        Teams.Visible.Add(TeamId);
        Teams.Changeable.Add(TeamId);
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        CanChange(await LimitIn(new { level = "team", scopeId = TeamId })).ShouldBe((false, false));
    }

    /// <summary>An agent that may only read cannot change anything for its user, whatever the user's roles allow.</summary>
    [Fact]
    public async Task List_ReadScopeOnly_CanChangeNothing()
    {
        SignInAs(Factory.AdminId, AppScopes.Read);
        CanChange(await LimitIn(new { })).Standard.ShouldBeFalse();

        SignInAs(Factory.AdminId, AppScopes.Write);
        CanChange(await LimitIn(new { })).Standard.ShouldBeTrue();
    }

    [Fact]
    public async Task List_ManySettings_AsksTheScopeOnce()
    {
        SignInAsMember(ownTeam: true);

        (await SettingsIn(new { level = "team", scopeId = TeamId })).Count.ShouldBeGreaterThan(1);

        Teams.Checks.ShouldBe(1);
        Teams.ChangeChecks.ShouldBe(1);
    }

    [Fact]
    public async Task List_Search_MatchesLabelOrName()
    {
        var list = await Query("list_settings", new { search = "WINDOW" });

        list.Body.EnumerateArray().Select(s => s.GetProperty("name").GetString()).ShouldBe(["test.window"]);
    }

    [Fact]
    public async Task List_ViewerSeesValues()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        var limit = await LimitIn(new { });

        limit.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("10");
    }

    [Fact]
    public async Task List_PlannedChange_ShownAsUpcoming()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("10", Now.AddDays(-1)), ("12", Now.AddDays(5)));

        var limit = await LimitIn(new { });

        limit.GetProperty("upcoming").EnumerateArray().Select(e => e.GetProperty("value").GetString()).ShouldBe(["12"]);
    }

    /// <summary>Withdrawing needs the record of the planned change.</summary>
    [Fact]
    public async Task List_PlannedChangesOfTwoLevels_NameTheirLevelAndRecord()
    {
        SignInAsMember(ownTeam: false);
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("10", Now.AddDays(-1)), ("12", Now.AddDays(5)));
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)), ("4", Now.AddDays(2)));

        var limit = await LimitIn(new { level = "team", scopeId = TeamId });

        var records = limit.GetProperty("records").EnumerateArray().ToDictionary(r => r.GetProperty("level").GetString()!, r => r.GetProperty("settingId").GetGuid());
        limit.GetProperty("upcoming").EnumerateArray()
            .Select(e => (e.GetProperty("value").GetString(), e.GetProperty("level").GetString(), e.GetProperty("settingId").GetGuid()))
            .ShouldBe([("4", "team", records["team"]), ("12", "standard", records["standard"])]);
    }

    [Fact]
    public async Task List_LastChangeShowsUserAndReason()
    {
        var input = new { name = "test.limit", value = "12" };
        var preview = await Preview("change_setting", input);
        (await Execute("change_setting", input, TokenOf(preview), "budget cut")).ShouldSucceed();

        var change = (await LimitIn(new { })).GetProperty("lastChange");

        change.GetProperty("userName").GetString().ShouldBe(TestUsers.AdminName);
        change.GetProperty("reason").GetString().ShouldBe("budget cut");
    }

    [Fact]
    public async Task List_NoScope_ListsStandardRecordWithoutCheckingScopes()
    {
        Teams.Visible.Add(TeamId);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));
        Factory.InsertSettingRecord("test.limit", "team", Guid.NewGuid(), ("4", Now.AddDays(-1)));

        var records = (await LimitIn(new { })).GetProperty("records").EnumerateArray().ToList();

        records.Select(r => r.GetProperty("level").GetString()).ShouldBe(["standard"]);
        Teams.Checks.ShouldBe(0);
    }

    [Fact]
    public async Task List_Scope_ListsStandardAndThatScopeOnly()
    {
        Teams.Visible.Add(TeamId);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));
        Factory.InsertSettingRecord("test.limit", "team", Guid.NewGuid(), ("4", Now.AddDays(-1)));

        var records = (await LimitIn(new { level = "team", scopeId = TeamId })).GetProperty("records").EnumerateArray().ToList();

        records.Select(r => r.GetProperty("level").GetString()).ShouldBe(["standard", "team"]);
        records[1].GetProperty("scopeId").GetGuid().ShouldBe(TeamId);
        Teams.Checks.ShouldBe(1);
    }

    [Fact]
    public async Task List_ScopeNotVisible_ListsStandardOnly()
    {
        var hidden = Guid.NewGuid();
        Factory.InsertSettingRecord("test.limit", "team", hidden, ("4", Now.AddDays(-1)));

        var limit = await LimitIn(new { level = "team", scopeId = hidden });

        limit.GetProperty("records").EnumerateArray().Select(r => r.GetProperty("level").GetString()).ShouldBe(["standard"]);
        limit.GetProperty("inForce").GetProperty("level").GetString().ShouldBe("standard");
    }

    [Fact]
    public async Task List_Scope_InForceIsTheScopeValue()
    {
        Teams.Visible.Add(TeamId);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));

        var inForce = (await LimitIn(new { level = "team", scopeId = TeamId })).GetProperty("inForce");

        inForce.GetProperty("value").GetString().ShouldBe("3");
        inForce.GetProperty("level").GetString().ShouldBe("team");
    }

    [Fact]
    [Covers("list_settings", "validation.failed")]
    public async Task List_SearchTooLong_Refused()
        => (await Query("list_settings", new { search = new string('x', 201) })).ShouldHaveFieldError("search", "setting.search_too_long");
}
