using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class ListSettingsTests : SettingTestBase
{
    private DateTimeOffset Now => Factory.Time.GetUtcNow();

    private async Task<JsonElement> LimitIn(object input)
    {
        var list = await Query("list_settings", input);
        list.ShouldSucceed();
        return list.Body.EnumerateArray().Single(s => s.GetProperty("name").GetString() == "test.limit");
    }

    [Fact]
    [Covers("list_settings", Case.HappyPath)]
    public async Task List_Declared_ReturnsValueRangeAndRule()
    {
        var list = await Query("list_settings", new { });

        list.ShouldSucceed();
        list.Body.EnumerateArray().Select(s => s.GetProperty("name").GetString()).ShouldBe(["project.open_task_limit", "test.fee", "test.limit", "test.window"]);
        var limit = list.Body[2];
        limit.GetProperty("label").GetString().ShouldBe("Test limit");
        limit.GetProperty("type").GetString().ShouldBe("int");
        limit.GetProperty("levels").EnumerateArray().Select(l => l.GetString()).ShouldBe(["standard", "team"]);
        limit.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("10");
        limit.GetProperty("inForce").GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        limit.GetProperty("min").GetProperty("reason").GetString().ShouldBe("Room for one.");
        limit.GetProperty("max").GetProperty("value").GetString().ShouldBe("50");
        limit.GetProperty("max").GetProperty("ruleId").GetString().ShouldBe("test.cap");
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
