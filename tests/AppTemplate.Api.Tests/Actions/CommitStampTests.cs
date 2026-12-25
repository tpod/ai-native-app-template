using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Actions;

/// <summary>An <c>ICommitStamped</c> entity records the commit, not the preview, and never shows the stamp as a change.</summary>
public sealed class CommitStampTests : ApiTestBase
{
    protected override void ConfigureServices(IServiceCollection services) => StampedNoteFixture.Register(services);

    [Fact]
    public async Task Execute_ClockMovedSincePreview_StillMatchesAndStampsCommitTime()
    {
        var preview = await Preview("fixture_create_stamped_note", new { text = "hello" });
        preview.ShouldSucceed();
        Factory.Time.Advance(TimeSpan.FromMinutes(2));
        var committedAt = Factory.Time.GetUtcNow();

        var execute = await Execute("fixture_create_stamped_note", new { text = "hello" }, TokenOf(preview));

        execute.ShouldSucceed();
        using var scope = Factory.Services.CreateScope();
        var note = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<StampedNote>()
            .SingleAsync(TestContext.Current.CancellationToken);
        note.RecordedAt.ShouldBe(committedAt);
    }

    [Fact]
    public async Task Preview_StampedEntity_ShowsNoRecordedAtChange()
    {
        var preview = await Preview("fixture_create_stamped_note", new { text = "hello" });

        preview.ShouldSucceed();
        var fields = preview.Body.GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("field").GetString()).ToList();
        fields.ShouldNotBeEmpty();
        fields.ShouldNotContain("recordedAt");
    }
}
