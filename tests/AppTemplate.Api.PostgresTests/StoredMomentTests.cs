using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Npgsql refuses a moment whose offset is not zero, so without the conversion a caller's <c>+01:00</c> fails here.</summary>
public sealed class StoredMomentTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    private static readonly DateTimeOffset SummerMorning = new(2026, 7, 9, 10, 0, 0, TimeSpan.FromHours(1));

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await using var db = NewContext();
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "ScheduledNotes" (
                "Id" uuid PRIMARY KEY,
                "DueAt" timestamp with time zone NOT NULL,
                "RemindAt" timestamp with time zone NULL,
                "Version" integer NOT NULL
            );
            """,
            Ct);
    }

    protected override void ConfigureServices(IServiceCollection services) => ScheduledNoteFixture.Register(services);

    [Fact]
    public async Task Execute_MomentWithOffset_StoresTheSameMomentAndFindsIt()
    {
        await PreviewAndExecute(
            "fixture_create_scheduled_note", new { dueAt = "2026-07-09T10:00:00+01:00", remindAt = "2026-07-09T08:30:00-01:00" });
        await PreviewAndExecute("fixture_create_scheduled_note", new { dueAt = "2026-07-09T09:30:00Z" });

        using var scope = Services.CreateScope();
        var notes = scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<ScheduledNote>();
        var sorted = await notes.OrderByDescending(n => n.DueAt).ToListAsync(Ct);
        sorted.Count.ShouldBe(2);
        sorted[1].DueAt.ShouldBe(SummerMorning);
        sorted.ShouldAllBe(n => n.DueAt.Offset == TimeSpan.Zero);
        sorted[1].RemindAt.ShouldBe(new DateTimeOffset(2026, 7, 9, 9, 30, 0, TimeSpan.Zero));
        (await notes.CountAsync(n => n.DueAt <= SummerMorning, Ct)).ShouldBe(1);
    }
}
