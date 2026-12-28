using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A run planned by an older or a newer build of the app still works, or ends with a person seeing it.</summary>
public sealed class InputVersionTests : ScheduleTestBase
{
    private readonly CapturingLoggerProvider _logs = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Run_OlderVersion_IsUpgradedStepByStep()
    {
        var id = await PlanAndWait("stamp");
        Store("fixture_tag_note", 1, $$"""{"note":"{{id}}"}""");

        await RunScheduledAsync();

        (await OnlyRun()).State.ShouldBe(RunState.Done);
        (await TextOfNote()).ShouldBe("untagged");
    }

    [Fact]
    public async Task Run_FormerName_RunsTheRenamedAction()
    {
        var id = await PlanAndWait("stamp");
        Store("fixture_label_note", 3, $$"""{"noteId":"{{id}}","tag":"kept"}""");

        await RunScheduledAsync();

        (await OnlyRun()).State.ShouldBe(RunState.Done);
        (await TextOfNote()).ShouldBe("kept");
    }

    [Fact]
    public async Task Run_NewerVersionThanTheCode_NeedsAttention()
    {
        var id = await PlanAndWait("stamp");
        Store("fixture_tag_note", 4, $$"""{"noteId":"{{id}}","tag":"kept"}""");

        await RunScheduledAsync();

        await ShouldNeedAttention("4");
    }

    [Fact]
    public async Task Run_UnknownAction_NeedsAttention()
    {
        await PlanAndWait("stamp");
        Store("fixture_gone", 1, "{}");

        await RunScheduledAsync();

        await ShouldNeedAttention("fixture_gone");
    }

    [Fact]
    public async Task Run_GroupNoLongerDeclared_NeedsAttention()
    {
        await PlanAndWait("stamp");
        ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET \"Group\" = 'gone'"));

        await RunScheduledAsync();

        await ShouldNeedAttention("gone");
    }

    [Fact]
    public async Task Run_GroupNoLongerDeclaredNotDueYet_IsLeftAlone()
    {
        await Plan(new { subjectId = await CreateNote() });
        ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET \"Group\" = 'gone'"));

        (await RunScheduledAsync()).ShouldBe(0);

        (await OnlyRun()).State.ShouldBe(RunState.Planned);
    }

    [Fact]
    public async Task Startup_OpenRunThatCannotRun_IsLogged()
    {
        await Plan(new { subjectId = await CreateNote() });
        await Plan(new { subjectId = await CreateNote() });
        Store("fixture_gone", 1, "{}");
        await Plan(new { subjectId = await CreateNote() });

        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ScheduleStartupReport>().LogAsync(Ct);

        var entry = _logs.Entries.Where(l => l.Category == typeof(ScheduleStartupReport).FullName).ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Error);
        entry.Message.ShouldContain("2 planned runs");
        entry.Message.ShouldContain("fixture_gone");
    }

    private async Task ShouldNeedAttention(string named)
    {
        var run = await OnlyRun();
        (run.State, run.LastErrorCode).ShouldBe((RunState.NeedsAttention, "schedule.cannot_run"));
        run.LastError.ShouldNotBeNull().ShouldContain(named);
        (await History("schedule.run_needs_attention")).ShouldHaveSingleItem();
        (await History("note.edited")).ShouldBeEmpty();
    }

    /// <summary>Makes every run look as if another build of the app had planned it.</summary>
    private void Store(string action, int version, string input)
        => ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET Action = {action}, InputVersion = {version}, Input = {input}"));

    private async Task<string> TextOfNote()
        => (await WithDb(db => db.Set<Fixtures.Notes.Note>().AsNoTracking().SingleAsync(Ct))).Text.Value;
}
