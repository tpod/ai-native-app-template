using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Data;

/// <summary>Every moment is stored in UTC, whatever offset the caller sent. The Postgres suite has the same test of the columns.</summary>
public sealed class StoredMomentTests : ApiTestBase
{
    private static readonly DateTimeOffset SummerMorning = new(2026, 7, 9, 10, 0, 0, TimeSpan.FromHours(1));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services) => ScheduledNoteFixture.Register(services);

    [Fact]
    public async Task Execute_MomentWithOffset_StoresTheSameMomentInUtc()
    {
        var id = await Create("2026-07-09T10:00:00+01:00", remindAt: "2026-07-09T08:30:00-01:00");

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var note = await db.Set<ScheduledNote>().SingleAsync(n => n.Id == NoteId.FromTrusted(id), Ct);
        note.DueAt.ShouldBe(SummerMorning);
        note.DueAt.Offset.ShouldBe(TimeSpan.Zero);
        note.RemindAt.ShouldNotBeNull().Offset.ShouldBe(TimeSpan.Zero);
        note.RemindAt.ShouldBe(new DateTimeOffset(2026, 7, 9, 9, 30, 0, TimeSpan.Zero));
    }

    [Fact]
    public async Task Query_ComparesAndSortsMoments_InTheDatabase()
    {
        var late = await Create("2026-07-09T10:00:00+01:00");
        var early = await Create("2026-07-09T09:59:59.5+01:00");
        var other = await Create("2026-07-10T00:00:00Z");

        using var scope = Factory.Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ScheduledNote>();

        (await notes.OrderBy(n => n.DueAt).Select(n => n.Id).ToListAsync(Ct)).Select(n => n.Value).ShouldBe([early, late, other]);
        (await notes.Where(n => n.DueAt < SummerMorning).Select(n => n.Id).ToListAsync(Ct)).Select(n => n.Value).ShouldBe([early]);
        (await notes.CountAsync(n => n.RemindAt == null || n.RemindAt < SummerMorning, Ct)).ShouldBe(3);
    }

    [Fact]
    public async Task Preview_MomentWithOffset_ShowsUtcInChangesAndPayload()
    {
        var preview = (await Preview("fixture_create_scheduled_note", new { dueAt = "2026-07-09T10:00:00+01:00" })).Body;

        var change = preview.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == "dueAt");
        change.GetProperty("after").GetString().ShouldNotBeNull().ShouldEndWith("Z");
        preview.GetProperty("sideEffects")[0].GetProperty("payload").GetProperty("dueAt").GetString().ShouldBe("2026-07-09T09:00:00Z");
    }

    [Fact]
    public async Task Execute_MomentWithOffset_StoresThePayloadInUtc()
    {
        await Create("2026-07-09T10:00:00+01:00");

        using var scope = Factory.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.SingleAsync(h => h.EventType == "scheduled_note.created", Ct);
        using var payload = JsonDocument.Parse(row.Payload);
        payload.RootElement.GetProperty("dueAt").GetString().ShouldBe("2026-07-09T09:00:00Z");
        payload.RootElement.GetProperty("remindAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private async Task<Guid> Create(string dueAt, string? remindAt = null)
    {
        var (_, execute) = await PreviewAndExecute("fixture_create_scheduled_note", new { dueAt, remindAt });
        return execute.Body.GetProperty("result").GetProperty("id").GetGuid();
    }
}
