using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>Notes that plan runs: arrange steps, and reading the rows back.</summary>
public abstract class ScheduleTestBase : ApiTestBase
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected DateTimeOffset Now => Factory.Time.GetUtcNow();

    protected override ApiFactory CreateFactory()
    {
        var factory = new ApiFactory();
        factory.Settings["Settings:TimeZone"] = "Europe/London";
        return factory;
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        GroupedNoteFixture.Register(services);
        PlannedNoteFixture.Register(services);
    }

    protected async Task<string> CreateNote(string text = "note")
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }

    protected async Task<string> CreateGroupedNote(string group = "team:a")
    {
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text = "note", group });
        e.ShouldSucceed();
        return IdFromChanges(p, "GroupedNote");
    }

    /// <summary>Runs <c>fixture_plan_note</c> and expects success.</summary>
    protected async Task Plan(object input) => (await PreviewAndExecute("fixture_plan_note", input)).execute.ShouldSucceed();

    /// <summary>Every run with the history row that planned it, in the order of planning.</summary>
    protected Task<List<ScheduledRun>> Runs()
        => WithDb(db => db.ScheduledRuns.AsNoTracking().Include(r => r.PlannedBy).OrderBy(r => r.Id).ToListAsync(Ct));

    protected async Task<ScheduledRun> OnlyRun() => (await Runs()).ShouldHaveSingleItem();

    /// <summary>Plans an action on a new note and moves the clock to its date.</summary>
    protected async Task<string> PlanAndWait(string plan, string text = "note")
    {
        var id = await CreateNote(text);
        await Plan(new { subjectId = id, plan });
        Factory.Time.Advance(TimeSpan.FromDays(1));
        return id;
    }

    protected void ChangeDb(Action<AppDbContext> change)
    {
        using var scope = Factory.Services.CreateScope();
        change(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    protected Task<List<HistoryEntry>> History(string? eventType = null)
        => WithDb(db => db.History.AsNoTracking().Where(h => eventType == null || h.EventType == eventType).OrderBy(h => h.Id).ToListAsync(Ct));

    protected async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> read)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    /// <summary>The change of one field in an answer.</summary>
    protected static JsonElement ChangeOf(ApiResponse response, string field)
        => response.Body.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == field);
}
