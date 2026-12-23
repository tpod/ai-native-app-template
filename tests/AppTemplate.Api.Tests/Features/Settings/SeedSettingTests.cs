using System.Net;
using AppTemplate.Api.Features.Settings;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Settings;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Settings;

public sealed class SeedSettingTests : SettingTestBase
{
    protected override bool SeedSettings => false;

    [Fact]
    [Covers("seed_setting", Case.HappyPath)]
    public async Task Execute_Unseeded_StoresDefaultWithHistory()
    {
        var (_, execute) = await PreviewAndExecute("seed_setting", new { name = "test.limit" });

        execute.ShouldSucceed();
        var record = Factory.ReadSettingRecord("test.limit", "standard", Guid.Empty).ShouldNotBeNull();
        record.Entries.Count.ShouldBe(1);
        record.Entries[0].Value.ShouldBe("10");
        var history = await Query("get_history", new { aggregateType = "SettingRecord", aggregateId = record.SettingId.ToString() });
        history.ShouldSucceed();
        history.Body.EnumerateArray().Select(i => i.GetProperty("eventType").GetString()).ShouldBe(["setting.seeded"]);
    }

    [Fact]
    public async Task Execute_AlreadySeeded_IsNoOp()
    {
        (await PreviewAndExecute("seed_setting", new { name = "test.limit" })).execute.ShouldSucceed();

        var preview = await Preview("seed_setting", new { name = "test.limit" });

        preview.ShouldSucceed();
        preview.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("seed_setting", "setting.not_found")]
    public async Task Preview_UnknownName_ReturnsNotFound()
        => (await Preview("seed_setting", new { name = "test.nope" })).ShouldFailWith("setting.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("seed_setting", Case.Stale)]
    public async Task Execute_SeededBySomeoneElseSincePreview_ReturnsStale()
    {
        var preview = await Preview("seed_setting", new { name = "test.limit" });
        (await PreviewAndExecute("seed_setting", new { name = "test.limit" })).execute.ShouldSucceed();

        var execute = await Execute("seed_setting", new { name = "test.limit" }, TokenOf(preview));

        execute.ShouldFailWith("preview.stale");
    }

    [Fact]
    public async Task Execute_MatchesTestSeed()
    {
        (await PreviewAndExecute("seed_setting", new { name = "test.limit" })).execute.ShouldSucceed();
        await using var seeded = new ApiFactory(includeFixtures: false);
        seeded.ConfigureTestServices += TestSettings.Register;
        _ = seeded.Services;

        Shape(Factory.ReadSettingRecord("test.limit", "standard", Guid.Empty).ShouldNotBeNull())
            .ShouldBe(Shape(seeded.ReadSettingRecord("test.limit", "standard", Guid.Empty).ShouldNotBeNull()));
    }

    /// <summary>
    /// The record without its ids, which differ by nature, and with only whether each entry was stamped: the test seed
    /// is stamped just before the test's clock starts, on purpose (see <see cref="ApiFactory.SettingsSeededAt"/>).
    /// </summary>
    private static string Shape(SettingRecordDto record)
        => $"{record.Name}|{record.Level}|{record.ScopeId}|{record.Version}|"
            + string.Join(";", record.Entries.Select(e => $"{e.Value}|{e.StartsAt}|{e.RecordedAt is not null}|{e.WithdrawnAt}"));
}
