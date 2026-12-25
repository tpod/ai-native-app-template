using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class WithdrawSettingChangeTests : SettingTestBase
{
    private DateTimeOffset Now => Factory.Time.GetUtcNow();

    /// <summary>Standard 5 since yesterday, 8 planned in ten days.</summary>
    private (Guid SettingId, Guid Current, Guid Planned) FiveNowEightPlanned()
    {
        var entries = Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Now.AddDays(-1)), ("8", Now.AddDays(10)));
        return (Factory.SettingRecordIdOf("test.limit", "standard", Guid.Empty), entries[0], entries[1]);
    }

    [Fact]
    [Covers("withdraw_setting_change", Case.HappyPath)]
    public async Task Withdraw_PlannedEntry_OlderValueStaysInForce()
    {
        var (settingId, _, planned) = FiveNowEightPlanned();

        var (_, execute) = await PreviewAndExecute("withdraw_setting_change", new { settingId, entryId = planned });

        execute.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromDays(11));
        (await ReadLimit()).Value.ShouldBe(5);
    }

    [Fact]
    public async Task Execute_ClockMovedSincePreview_Withdraws()
    {
        var (settingId, _, planned) = FiveNowEightPlanned();
        var preview = await Preview("withdraw_setting_change", new { settingId, entryId = planned });
        Factory.Time.Advance(TimeSpan.FromSeconds(30));

        var execute = await Execute("withdraw_setting_change", new { settingId, entryId = planned }, TokenOf(preview));

        execute.ShouldSucceed();
        var change = preview.Body.GetProperty("changes")[0];
        change.GetProperty("field").GetString().ShouldBe("withdrawnAt");
        change.GetProperty("after").GetString().ShouldBe("when saved");
    }

    [Fact]
    public async Task Preview_AlreadyWithdrawn_WarnsUnchanged()
    {
        var (settingId, _, planned) = FiveNowEightPlanned();
        (await PreviewAndExecute("withdraw_setting_change", new { settingId, entryId = planned })).execute.ShouldSucceed();

        var preview = await Preview("withdraw_setting_change", new { settingId, entryId = planned });

        preview.ShouldSucceed();
        WarningCodes(preview).ShouldBe(["setting.unchanged"]);
        preview.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("withdraw_setting_change", "setting.record_not_found")]
    public async Task Preview_UnknownRecord_ReturnsRecordNotFound()
        => (await Preview("withdraw_setting_change", new { settingId = Guid.NewGuid(), entryId = Guid.NewGuid() }))
            .ShouldFailWith("setting.record_not_found", HttpStatusCode.NotFound);

    [Fact]
    public async Task Preview_RecordOfHiddenScope_ReturnsRecordNotFound()
    {
        var planned = Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", Now.AddDays(10)))[0];
        var settingId = Factory.SettingRecordIdOf("test.limit", "team", TeamId);

        var preview = await Preview("withdraw_setting_change", new { settingId, entryId = planned });

        preview.ShouldFailWith("setting.record_not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    [Covers("withdraw_setting_change", "setting.entry_not_found")]
    public async Task Preview_UnknownEntry_ReturnsEntryNotFound()
    {
        var (settingId, _, _) = FiveNowEightPlanned();

        (await Preview("withdraw_setting_change", new { settingId, entryId = Guid.NewGuid() })).ShouldFailWith("setting.entry_not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    [Covers("withdraw_setting_change", "setting.entry_started")]
    public async Task Preview_StartedEntry_ReturnsEntryStarted()
    {
        var (settingId, current, _) = FiveNowEightPlanned();

        var preview = await Preview("withdraw_setting_change", new { settingId, entryId = current });

        preview.ShouldFailWith("setting.entry_started", HttpStatusCode.Conflict);
        preview.Body.GetProperty("suggestion").GetString()!.ShouldContain("change_setting");
    }

    [Fact]
    [Covers("withdraw_setting_change", "validation.failed")]
    public async Task Preview_EmptyIds_Refused()
        => (await Preview("withdraw_setting_change", new { settingId = Guid.Empty, entryId = Guid.Empty })).ShouldHaveFieldError("settingId", "setting.id_required");

    [Fact]
    [Covers("withdraw_setting_change", Case.Stale)]
    public async Task Execute_ChangedByOtherSincePreview_ReturnsStale()
    {
        var (settingId, _, planned) = FiveNowEightPlanned();
        var preview = await Preview("withdraw_setting_change", new { settingId, entryId = planned });
        (await PreviewAndExecute("change_setting", new { name = "test.limit", value = "6" })).execute.ShouldSucceed();

        var execute = await Execute("withdraw_setting_change", new { settingId, entryId = planned }, TokenOf(preview));

        execute.ShouldFailWith("preview.stale");
        StaleReasonOf(execute).ShouldBe("version_changed");
    }
}
