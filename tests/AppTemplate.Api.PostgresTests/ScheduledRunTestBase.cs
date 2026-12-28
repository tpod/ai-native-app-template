using System.Data.Common;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Notes with planned runs, and workers that a test starts itself.</summary>
public abstract class ScheduledRunTestBase(PostgresContainerFixture postgres) : NoteTestBase(postgres)
{
    private protected StopBeforeSave Stop { get; } = new();

    private protected RecordedCommands Commands { get; } = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        GroupedNoteFixture.Register(services);
        PlannedNoteFixture.Register(services);
        services.ConfigureDbContext<PostgresAppDbContext>(o => o.AddInterceptors(Stop, Commands));
    }

    protected static SchedulerProcessor WorkerOf(PostgresApiFactory host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.Services.GetRequiredService<SchedulerProcessor>();
    }

    /// <summary>A new note with a run that is due now.</summary>
    protected async Task<Guid> CreateNoteWithDueRun(string group = "test")
    {
        var id = await CreateNote("note");
        await PreviewAndExecute("fixture_plan_note", new { subjectId = id, group });
        await MakeDue(id);
        return id;
    }

    /// <summary>The clock is the real one here, so the date moves instead.</summary>
    protected async Task MakeDue(Guid noteId)
    {
        var subjectId = noteId.ToString("D");
        var past = DateTimeOffset.UtcNow.AddMinutes(-1);
        await using var db = NewContext();
        await db.ScheduledRuns.Where(r => r.SubjectId == subjectId && r.State == RunState.Planned)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.DueAt, past).SetProperty(r => r.ReadyAt, past), Ct);
    }

    protected async Task<List<ScheduledRun>> RunsOf(Guid? noteId = null)
    {
        var subjectId = noteId?.ToString("D");
        await using var db = NewContext();
        return await db.ScheduledRuns.AsNoTracking().Where(r => subjectId == null || r.SubjectId == subjectId).OrderBy(r => r.Id).ToListAsync(Ct);
    }

    /// <summary>How often a planned run changed the note, or any note.</summary>
    protected async Task<int> StampsOf(Guid? noteId = null)
    {
        var id = noteId?.ToString("D");
        await using var db = NewContext();
        return await db.History.CountAsync(h => h.EventType == "note.edited" && (id == null || h.AggregateId == id), Ct);
    }

    /// <summary>Stops a worker at the moment it would save, as a deploy or a crash can.</summary>
    private protected sealed class StopBeforeSave : SaveChangesInterceptor
    {
        private CancellationTokenSource? _worker;

        public void Next(CancellationTokenSource worker) => _worker = worker;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _worker, null) is { } worker)
            {
                await worker.CancelAsync();
                throw new OperationCanceledException(worker.Token);
            }

            return result;
        }
    }

    /// <summary>The statements that touch the planned runs, while it listens.</summary>
    private protected sealed class RecordedCommands : DbCommandInterceptor
    {
        public List<(string Sql, List<object?> Values, List<string> Names)>? Seen { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Seen is { } seen && command.CommandText.Contains("\"ScheduledRuns\"", StringComparison.Ordinal))
            {
                List<DbParameter> parameters = [.. command.Parameters.Cast<DbParameter>()];
                seen.Add((command.CommandText, [.. parameters.Select(p => p.Value)], [.. parameters.Select(p => p.ParameterName)]));
            }

            return ValueTask.FromResult(result);
        }
    }
}
