using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Rules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.History;

/// <summary>A committed change stores the setting values it read, so its history can say which limit applied.</summary>
public sealed class SettingUseTests : RuleTestBase
{
    protected override void ConfigureServices(IServiceCollection services) => SettingRuleNoteFixture.Register(services);

    [Fact]
    public async Task Execute_ActionReadsSetting_StoresOneUse()
    {
        var id = await CreateNote("short");

        (await PreviewAndExecute("fixture_sign_note_within_limit", new { noteId = id })).execute.ShouldSucceed();

        var signed = (await History()).Last();
        var use = (await Uses()).ShouldHaveSingleItem();
        use.ExecutionId.ShouldBe(signed.ExecutionId);
        use.Name.ShouldBe("test.limit");
        use.Value.ShouldBe("10");
        use.Level.ShouldBe("standard");
        use.Clamped.ShouldBeFalse();
    }

    [Fact]
    public async Task Execute_ActionReadsNoSetting_StoresNone()
    {
        await CreateNote("short");

        (await Uses()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_ActionReadsSetting_StoresNone()
    {
        var id = await CreateNote("short");

        (await Preview("fixture_sign_note_within_limit", new { noteId = id })).ShouldSucceed();

        (await Uses()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Execute_Stale_StoresNone()
    {
        var id = await CreateNote("short");
        var token = TokenOf(await Preview("fixture_sign_note_within_limit", new { noteId = id }));
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "brief" })).execute.ShouldSucceed();

        (await Execute("fixture_sign_note_within_limit", new { noteId = id }, token)).ShouldFailWith("preview.stale", System.Net.HttpStatusCode.Conflict);

        (await Uses()).ShouldBeEmpty();
    }

    private async Task<List<SettingUse>> Uses()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().SettingUses.AsNoTracking().ToListAsync(Ct);
    }

    private async Task<List<HistoryEntry>> History()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
    }
}
