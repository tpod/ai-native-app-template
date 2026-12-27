using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Settings;
using AppTemplate.Api.Settings;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class ChangeSettingTests : SettingTestBase
{
    private readonly BeforeNextSave _otherWriter = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSettingImpact<FeeImpact>();
    }

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Interceptors.Add(_otherWriter);
        return factory;
    }

    private DateTimeOffset Now => Factory.Time.GetUtcNow();

    [Fact]
    [Covers("change_setting", Case.HappyPath)]
    public async Task PreviewAndExecute_NewValueNow_StoresAndHistoryShowsIt()
    {
        var input = new { name = "test.limit", value = "5" };
        var preview = await Preview("change_setting", input);
        preview.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromMinutes(2));

        var execute = await Execute("change_setting", input, TokenOf(preview));

        execute.ShouldSucceed();
        (await ReadLimit()).Value.ShouldBe(5);
        var settingId = ResultOf(execute).GetProperty("settingId").GetGuid();
        var history = await Query("get_history", new { aggregateType = "SettingRecord", aggregateId = settingId.ToString() });
        history.ShouldSucceed();
        history.Body.EnumerateArray().ShouldHaveSingleItem().GetProperty("eventType").GetString().ShouldBe("setting.value_scheduled");
    }

    [Fact]
    public async Task Preview_NewValueNow_SummarySaysWhatAndFromWhen()
    {
        var preview = await Preview("change_setting", new { name = "test.limit", value = "5" });

        preview.ShouldSucceed();
        preview.Body.GetProperty("summary").GetString().ShouldBe("Set 'Test limit' to 5 items for the standard level, from now.");
    }

    [Fact]
    [Covers("change_setting", "setting.not_found")]
    public async Task Preview_UnknownName_ReturnsNotFound()
        => (await Preview("change_setting", new { name = "test.nope", value = "5" })).ShouldFailWith("setting.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("change_setting", "setting.level_not_allowed")]
    public async Task Preview_LevelTheSettingLacks_ReturnsLevelNotAllowed()
        => (await Preview("change_setting", new { name = "test.window", value = "1.00:00:00", level = "team", scopeId = TeamId }))
            .ShouldFailWith("setting.level_not_allowed");

    [Fact]
    [Covers("change_setting", "setting.scope_not_found")]
    public async Task Preview_ScopeNotVisible_ReturnsScopeNotFound()
        => (await Preview("change_setting", new { name = "test.limit", value = "5", level = "team", scopeId = TeamId }))
            .ShouldFailWith("setting.scope_not_found", HttpStatusCode.NotFound);

    private static object TeamLimit(string value) => new { name = "test.limit", value, level = "team", scopeId = TeamId };

    [Fact]
    public async Task Change_OwnTeam_MemberMay()
    {
        SignInAsMember(ownTeam: true);

        var (_, execute) = await PreviewAndExecute("change_setting", TeamLimit("5"));

        execute.ShouldSucceed();
        (await ReadLimit(TeamId)).Value.ShouldBe(5);
    }

    [Fact]
    [Covers("change_setting", "auth.forbidden")]
    public async Task Change_StandardValue_MemberIsRefused()
    {
        SignInAsMember(ownTeam: true);

        ShouldMissPermission(await Preview("change_setting", new { name = "test.limit", value = "5" }), "settings.manage");
    }

    [Fact]
    [Covers("change_setting", "auth.record_forbidden")]
    public async Task Change_OtherTeam_MemberIsRefused()
    {
        SignInAsMember(ownTeam: false);

        ShouldRefuseTeam(await Preview("change_setting", TeamLimit("5")));
    }

    [Fact]
    public async Task Change_HiddenTeam_MemberSeesNotFound()
    {
        SignInAsMember(ownTeam: true);
        Teams.Visible.Clear();

        (await Preview("change_setting", TeamLimit("5"))).ShouldFailWith("setting.scope_not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Change_Viewer_NeedsSettingsChange()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        ShouldMissPermission(await Preview("change_setting", new { name = "test.limit", value = "5" }), "settings.change");
    }

    [Fact]
    public async Task Execute_TeamLostSincePreview_KeepsOldValue()
    {
        SignInAsMember(ownTeam: true);
        var preview = await Preview("change_setting", TeamLimit("5"));
        preview.ShouldSucceed();
        Teams.Changeable.Clear();

        var execute = await Execute("change_setting", TeamLimit("5"), TokenOf(preview));

        execute.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        execute.Body.GetProperty("details").GetProperty("cause").GetProperty("code").GetString().ShouldBe("auth.record_forbidden");
        (await ReadLimit(TeamId)).Value.ShouldBe(10);
    }

    [Fact]
    public async Task Change_InProcess_NeedsNoUser()
    {
        Teams.Visible.Add(TeamId);
        var runner = Factory.Services.GetRequiredService<ActionRunner>();

        var result = await runner.RunAsync(
            "change_setting", TeamLimit("5"), null, TestContext.Current.CancellationToken, Cause.Job("test-job", "1"));

        result.IsT0.ShouldBeTrue();
        (await ReadLimit(TeamId)).Value.ShouldBe(5);
    }

    [Fact]
    [Covers("change_setting", "setting.out_of_range")]
    public async Task Preview_AboveRuleSetMax_NamesTheRule()
    {
        var preview = await Preview("change_setting", new { name = "test.limit", value = "51" });

        preview.ShouldFailWith("setting.out_of_range", HttpStatusCode.UnprocessableEntity);
        var details = preview.Body.GetProperty("details");
        details.GetProperty("max").GetString().ShouldBe("50");
        details.GetProperty("maxSetBy").GetProperty("id").GetString().ShouldBe("test.cap");
        preview.Body.GetProperty("suggestion").GetString()!.ShouldContain("from 1 to 50 items");
    }

    [Fact]
    [Covers("change_setting", "setting.starts_in_past")]
    public async Task Preview_StartsOnTodayInZone_Refused()
    {
        // 23:30 UTC on 9 March is already 10 March in Stockholm.
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 3, 9, 23, 30, 0, TimeSpan.Zero));

        var preview = await Preview("change_setting", new { name = "test.limit", value = "5", startsOn = "2026-03-10" });

        preview.ShouldFailWith("setting.starts_in_past", HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Preview_SameValueStartingYesterday_RefusedNotUnchanged()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 3, 9, 12, 0, 0, TimeSpan.Zero));
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Now.AddDays(-3)));

        var preview = await Preview("change_setting", new { name = "test.limit", value = "5", startsOn = "2026-03-08" });

        preview.ShouldFailWith("setting.starts_in_past", HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Preview_StartsOnTomorrowInZone_Accepted()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 3, 9, 23, 30, 0, TimeSpan.Zero));

        var preview = await Preview("change_setting", new { name = "test.limit", value = "5", startsOn = "2026-03-11" });

        preview.ShouldSucceed();
        preview.Body.GetProperty("summary").GetString()!.ShouldEndWith("from 2026-03-11.");
    }

    [Fact]
    public async Task Execute_DayStartedSincePreview_ReturnsStaleWithCause()
    {
        // 23:58 in Stockholm; 10 March starts there two minutes later, well within the token's lifetime.
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 3, 9, 22, 58, 0, TimeSpan.Zero));
        var input = new { name = "test.limit", value = "5", startsOn = "2026-03-10" };
        var preview = await Preview("change_setting", input);
        preview.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromMinutes(3));

        var execute = await Execute("change_setting", input, TokenOf(preview));

        execute.ShouldFailWith("preview.stale");
        execute.Body.GetProperty("details").GetProperty("cause").GetProperty("code").GetString().ShouldBe("setting.starts_in_past");
    }

    [Theory]
    [Covers("change_setting", "validation.failed")]
    [InlineData("7,5")]
    [InlineData(" 10 ")]
    [InlineData("10 items")]
    [InlineData("1e3")]
    public async Task Preview_LocalFormat_RefusedWithFormatSuggestion(string value)
    {
        var preview = await Preview("change_setting", new { name = "test.limit", value });

        preview.ShouldHaveFieldError("value", "setting.value_invalid");
        preview.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("suggestion").GetString()!.ShouldContain("a whole number such as 10");
    }

    [Fact]
    public async Task Preview_TeamScopeForStandardLevel_RefusedAsInvalid()
        => (await Preview("change_setting", new { name = "test.limit", value = "5", scopeId = TeamId })).ShouldHaveFieldError("scopeId", "setting.scope_unexpected");

    [Fact]
    [Covers("change_setting", Case.Stale)]
    public async Task Execute_ChangedByOtherSincePreview_ReturnsStale()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("10", Now.AddDays(-1)));
        var input = new { name = "test.limit", value = "5" };
        var preview = await Preview("change_setting", input);
        (await PreviewAndExecute("change_setting", new { name = "test.limit", value = "6" })).execute.ShouldSucceed();

        var execute = await Execute("change_setting", input, TokenOf(preview));

        execute.ShouldFailWith("preview.stale");
        StaleReasonOf(execute).ShouldBe("version_changed");
    }

    [Fact]
    public async Task Preview_SameValueSameRecord_WarnsUnchanged()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Now.AddDays(-1)));

        var preview = await Preview("change_setting", new { name = "test.limit", value = "5" });

        preview.ShouldSucceed();
        WarningCodes(preview).ShouldBe(["setting.unchanged"]);
        preview.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Preview_PinTeamToStandardValue_IsARealChange()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Now.AddDays(-1)));
        Teams.Visible.Add(TeamId);

        var (_, execute) = await PreviewAndExecute("change_setting", new { name = "test.limit", value = "5", level = "team", scopeId = TeamId });

        execute.ShouldSucceed();
        var value = await ReadLimit(TeamId);
        value.Level.ShouldBe("team");
        value.Value.ShouldBe(5);
    }

    [Fact]
    public async Task Preview_PlannedLaterEntry_WarnsChangePlanned()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Now.AddDays(-1)), ("8", Now.AddDays(10)));

        var preview = await Preview("change_setting", new { name = "test.limit", value = "12" });

        preview.ShouldSucceed();
        var warning = preview.Body.GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem();
        warning.GetProperty("code").GetString().ShouldBe("setting.change_planned");
        warning.GetProperty("message").GetString()!.ShouldContain("8 items is planned from");
    }

    [Fact]
    public async Task Execute_ConcurrentFirstChange_ReturnsStaleConcurrentWrite()
    {
        // The standard level is stored from the start, so the first change of a scope is the one that creates a record.
        Teams.Visible.Add(TeamId);
        var input = new { name = "test.limit", value = "5", level = "team", scopeId = TeamId };
        var preview = await Preview("change_setting", input);
        _otherWriter.Run(() => Factory.InsertSettingRecord("test.limit", "team", TeamId, ("7", Now.AddMinutes(-1))));

        var execute = await Execute("change_setting", input, TokenOf(preview));

        _otherWriter.HasRun.ShouldBeTrue();
        execute.ShouldFailWith("preview.stale");
        StaleReasonOf(execute).ShouldBe("concurrent_write");
    }

    [Fact]
    public async Task Preview_SettingWithAnImpact_SummaryEndsWithIt()
    {
        var preview = await Preview("change_setting", new { name = "test.fee", value = "9" });

        preview.ShouldSucceed();
        preview.Body.GetProperty("summary").GetString()!.ShouldEndWith("Going from 7.5 to 9 affects the standard level.");
    }

    private sealed class FeeImpact : ISettingImpact
    {
        public string SettingName => TestSettings.Fee.Name;

        public Task<string?> Describe(string currentText, string proposedText, SettingScope? scope, ActionContext ctx)
            => Task.FromResult<string?>($"Going from {currentText} to {proposedText} affects {(scope is null ? "the standard level" : "one scope")}.");
    }
}
