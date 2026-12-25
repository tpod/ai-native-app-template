using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class GetSettingTests : SettingTestBase
{
    private DateTimeOffset Now => Factory.Time.GetUtcNow();

    [Fact]
    [Covers("get_setting", Case.HappyPath)]
    public async Task Get_Stored_ReturnsValueInForceAndEntries()
    {
        var get = await Query("get_setting", new { name = "test.limit" });

        get.ShouldSucceed();
        get.Body.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("10");
        get.Body.GetProperty("firstValueAt").GetDateTimeOffset().ShouldBe(Factory.SettingsSeededAt);
        get.Body.GetProperty("entries").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Get_AtBeforeFirstValue_InForceNullWithFirstValueAt()
    {
        var get = await Query("get_setting", new { name = "test.limit", at = Now.AddDays(-30) });

        get.ShouldSucceed();
        get.Body.GetProperty("inForce").ValueKind.ShouldBe(JsonValueKind.Null);
        get.Body.GetProperty("firstValueAt").GetDateTimeOffset().ShouldBe(Factory.SettingsSeededAt);
    }

    [Fact]
    public async Task Get_AtThirdMarch_ReturnsValueThenNotNow()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero));
        Factory.InsertSettingRecord(
            "test.limit", "standard", Guid.Empty,
            ("10", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            ("7", new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)),
            ("12", new DateTimeOffset(2026, 3, 20, 0, 0, 0, TimeSpan.Zero)));

        var then = await Query("get_setting", new { name = "test.limit", at = new DateTimeOffset(2026, 3, 3, 12, 0, 0, TimeSpan.Zero) });
        var now = await Query("get_setting", new { name = "test.limit" });

        then.Body.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("7");
        now.Body.GetProperty("inForce").GetProperty("value").GetString().ShouldBe("12");
    }

    [Fact]
    public async Task Get_Scope_ReturnsWinningLevelAndScopeEntries()
    {
        Teams.Visible.Add(TeamId);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));

        var get = await Query("get_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        get.Body.GetProperty("inForce").GetProperty("level").GetString().ShouldBe("team");
        get.Body.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("value").GetString()).ShouldBe(["3"]);
    }

    [Fact]
    public async Task Get_ManyScopesStored_ChecksOnlyTheOneAsked()
    {
        Teams.Visible.Add(TeamId);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));
        Factory.InsertSettingRecord("test.limit", "team", Guid.NewGuid(), ("4", Now.AddDays(-1)));
        Factory.InsertSettingRecord("test.limit", "team", Guid.NewGuid(), ("5", Now.AddDays(-1)));

        var get = await Query("get_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        get.ShouldSucceed();
        Teams.Checks.ShouldBe(1);
    }

    [Fact]
    [Covers("get_setting", "setting.not_found")]
    public async Task Get_UnknownName_ReturnsNotFound()
        => (await Query("get_setting", new { name = "test.nope" })).ShouldFailWith("setting.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_setting", "setting.level_not_allowed")]
    public async Task Get_LevelTheSettingLacks_ReturnsLevelNotAllowed()
        => (await Query("get_setting", new { name = "test.window", level = "team", scopeId = TeamId })).ShouldFailWith("setting.level_not_allowed");

    [Fact]
    [Covers("get_setting", "setting.scope_not_found")]
    public async Task Get_ScopeNotVisible_ReturnsScopeNotFound()
        => (await Query("get_setting", new { name = "test.limit", level = "team", scopeId = TeamId })).ShouldFailWith("setting.scope_not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_setting", "validation.failed")]
    public async Task Get_LevelWithoutScope_Refused()
        => (await Query("get_setting", new { name = "test.limit", level = "team" })).ShouldHaveFieldError("scopeId", "setting.scope_required");
}
