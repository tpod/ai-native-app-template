using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Settings;

public sealed class SettingReaderTests : ApiTestBase
{
    private static readonly Guid TeamId = Guid.NewGuid();

    // Without stored defaults, to see what the reader does before the seeder has run.
    protected override ApiFactory CreateFactory() => new(seedSettings: false);

    protected override void ConfigureServices(IServiceCollection services) => TestSettings.Register(services);

    private async Task<ReadTestSettingResult> Read(object input)
    {
        var response = await Query("fixture_read_test_setting", input);
        response.ShouldSucceed();
        return response.Body.Deserialize<ReadTestSettingResult>(JsonSerializerOptions.Web)!;
    }

    [Fact]
    public async Task Get_NoRecord_ReturnsDefaultFlagged()
    {
        var value = await Read(new { });

        value.Value.ShouldBe(10);
        value.IsDefault.ShouldBeTrue();
        value.Level.ShouldBe("standard");
    }

    [Fact]
    public async Task Get_ProjectScopeOverStandard_ReturnsTeamLevel()
    {
        var now = Factory.Time.GetUtcNow();
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", now.AddDays(-2)));
        var entry = Factory.InsertSettingRecord("test.limit", "team", TeamId, ("3", now.AddDays(-1)))[0];

        var value = await Read(new { teamId = TeamId });

        value.Value.ShouldBe(3);
        value.Level.ShouldBe("team");
        value.ScopeId.ShouldBe(TeamId);
        value.EntryId.ShouldBe(entry);
    }

    [Fact]
    public async Task Get_AtBeforeChange_ReturnsOlderValue()
    {
        var now = Factory.Time.GetUtcNow();
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", now.AddDays(-10)), ("7", now.AddDays(-1)));

        (await Read(new { at = now.AddDays(-5) })).Value.ShouldBe(5);
    }

    [Fact]
    public async Task Get_SameValueTwice_RecordsItOnceInSettingsUsed()
        => (await Read(new { twice = true })).Used.ShouldBe(1);

    [Fact]
    public async Task Get_ReadsUntracked_TrackerStaysEmpty()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("5", Factory.Time.GetUtcNow().AddDays(-1)));

        var value = await Read(new { });

        value.Value.ShouldBe(5);
        value.Tracked.ShouldBe(0);
    }
}
