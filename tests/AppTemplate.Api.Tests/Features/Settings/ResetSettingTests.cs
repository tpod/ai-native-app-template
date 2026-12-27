using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class ResetSettingTests : SettingTestBase
{
    private DateTimeOffset Now => Factory.Time.GetUtcNow();

    private void PinTeamTo3()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Now.AddDays(-2)));
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)));
        Teams.Visible.Add(TeamId);
    }

    [Fact]
    [Covers("reset_setting", Case.HappyPath)]
    public async Task Reset_TeamPin_FollowsStandardAgain()
    {
        PinTeamTo3();

        var (_, execute) = await PreviewAndExecute("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        execute.ShouldSucceed();
        var value = await ReadLimit(TeamId);
        value.Level.ShouldBe("standard");
        value.Value.ShouldBe(5);
    }

    [Fact]
    public async Task Reset_OwnTeam_MemberMay()
    {
        PinTeamTo3();
        SignInAsMember(ownTeam: true);

        var (_, execute) = await PreviewAndExecute("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        execute.ShouldSucceed();
        (await ReadLimit(TeamId)).Value.ShouldBe(5);
    }

    [Fact]
    [Covers("reset_setting", "auth.record_forbidden")]
    public async Task Reset_OtherTeam_MemberIsRefused()
    {
        PinTeamTo3();
        SignInAsMember(ownTeam: false);

        ShouldRefuseTeam(await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId }));
    }

    /// <summary>test.fee names no permission, so its own values are for administrators too.</summary>
    [Fact]
    [Covers("reset_setting", "auth.forbidden")]
    public async Task Reset_SettingWithoutPermission_MemberIsRefused()
    {
        SignInAsMember(ownTeam: true);

        ShouldMissPermission(await Preview("reset_setting", new { name = "test.fee", level = "team", scopeId = TeamId }), "settings.manage");
    }

    [Fact]
    public async Task Preview_NothingPinned_WarnsUnchanged()
    {
        Teams.Visible.Add(TeamId);

        var preview = await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        preview.ShouldSucceed();
        WarningCodes(preview).ShouldBe(["setting.unchanged"]);
        preview.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Preview_PinWithLaterPlannedPin_WarnsPlanned()
    {
        PinTeamTo3();
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(-1)), ("4", Now.AddDays(10)));

        var preview = await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        preview.ShouldSucceed();
        WarningCodes(preview).ShouldBe(["setting.change_planned"]);
    }

    [Fact]
    public async Task Preview_OnlyAPlannedPin_WarnsUnchangedAndPlanned()
    {
        Teams.Visible.Add(TeamId);
        Factory.InsertSettingRecord("test.limit", "team", TeamId, ("4", Now.AddDays(10)));

        var preview = await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId });

        preview.ShouldSucceed();
        WarningCodes(preview).ShouldBe(["setting.unchanged", "setting.change_planned"]);
        preview.Body.GetProperty("warnings")[1].GetProperty("message").GetString()!.ShouldContain("withdraw_setting_change");
    }

    [Fact]
    [Covers("reset_setting", "setting.not_found")]
    public async Task Preview_UnknownName_ReturnsNotFound()
        => (await Preview("reset_setting", new { name = "test.nope", level = "team", scopeId = TeamId })).ShouldFailWith("setting.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("reset_setting", "setting.level_not_allowed")]
    public async Task Preview_LevelTheSettingLacks_ReturnsLevelNotAllowed()
        => (await Preview("reset_setting", new { name = "test.window", level = "team", scopeId = TeamId })).ShouldFailWith("setting.level_not_allowed");

    [Fact]
    [Covers("reset_setting", "setting.scope_not_found")]
    public async Task Preview_ScopeNotVisible_ReturnsScopeNotFound()
        => (await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId })).ShouldFailWith("setting.scope_not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("reset_setting", "setting.starts_in_past")]
    public async Task Preview_StartsOnToday_Refused()
    {
        PinTeamTo3();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm")).DateTime);

        var preview = await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId, startsOn = today.ToString("yyyy-MM-dd") });

        preview.ShouldFailWith("setting.starts_in_past", HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Preview_NothingPinnedStartingYesterday_RefusedNotUnchanged()
    {
        Teams.Visible.Add(TeamId);
        var yesterday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm")).DateTime).AddDays(-1);

        var preview = await Preview("reset_setting", new { name = "test.limit", level = "team", scopeId = TeamId, startsOn = yesterday.ToString("yyyy-MM-dd") });

        preview.ShouldFailWith("setting.starts_in_past", HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    [Covers("reset_setting", "validation.failed")]
    public async Task Preview_StandardLevel_RefusedWithChangeSuggestion()
    {
        var preview = await Preview("reset_setting", new { name = "test.limit", level = "standard", scopeId = TeamId });

        preview.ShouldHaveFieldError("level", "setting.reset_standard");
        preview.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("suggestion").GetString()!.ShouldContain("change_setting");
    }

    [Fact]
    [Covers("reset_setting", Case.Stale)]
    public async Task Execute_ChangedByOtherSincePreview_ReturnsStale()
    {
        PinTeamTo3();
        var input = new { name = "test.limit", level = "team", scopeId = TeamId };
        var preview = await Preview("reset_setting", input);
        (await PreviewAndExecute("change_setting", new { name = "test.limit", value = "4", level = "team", scopeId = TeamId })).execute.ShouldSucceed();

        var execute = await Execute("reset_setting", input, TokenOf(preview));

        execute.ShouldFailWith("preview.stale");
        StaleReasonOf(execute).ShouldBe("version_changed");
    }
}
