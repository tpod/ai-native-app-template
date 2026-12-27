using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// The migration that added causes to history keeps the rows from before it. It names one migration of the template, so
/// it is deleted together with the migrations when an app starts with its own <c>InitialCreate</c>.
/// </summary>
public sealed class HistoryCauseMigrationTests(PostgresContainerFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Migrate_HistoryRowsBeforeCauses_KeepThemWithNullCause()
    {
        var options = new DbContextOptionsBuilder<PostgresAppDbContext>().UseNpgsql(await postgres.CreateEmptyDatabaseAsync()).Options;
        await using var db = new PostgresAppDbContext(options, []);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261223180846_AddSettings", Ct);
        await db.Database.ExecuteSqlAsync(
            $$"""
            INSERT INTO "History" ("AggregateType", "AggregateId", "AggregateVersion", "EventType", "EventVersion", "Payload", "OccurredAt", "ExecutionId", "Action", "Channel")
            VALUES ('Note', 'n-1', 1, 'note.created', 1, '{"text":"old"}', now(), {{Guid.CreateVersion7()}}, 'fixture_create_note', 'http')
            """,
            Ct);

        await db.Database.MigrateAsync(Ct);

        var row = await db.History.AsNoTracking().SingleAsync(Ct);
        row.CorrelationId.ShouldBeNull();
        row.CausationId.ShouldBeNull();
        row.CauseKind.ShouldBeNull();
        (await db.SettingUses.CountAsync(Ct)).ShouldBe(0);
    }
}
