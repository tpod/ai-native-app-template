using System.Net;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

/// <summary>What the actions that a person uses on a planned run share: who may use them.</summary>
public abstract class RunActionTestBase : ScheduleTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<GroupedNoteManagers>();
        services.AddSingleton<IManagesSchedule>(sp => sp.GetRequiredService<GroupedNoteManagers>());
    }

    protected async Task<ScheduledRun> PlannedRun(string plan = "stamp")
    {
        await Plan(new { subjectId = await CreateNote(), plan });
        return await OnlyRun();
    }

    /// <summary>A run that could not proceed: its note does not exist.</summary>
    protected async Task<ScheduledRun> RunThatNeedsAttention()
    {
        await Plan(new { subjectId = await CreateNote(), noteId = Guid.NewGuid() });
        Factory.Time.Advance(TimeSpan.FromDays(1));
        await RunScheduledAsync();
        var run = await OnlyRun();
        run.State.ShouldBe(RunState.NeedsAttention);
        return run;
    }

    protected async Task<ScheduledRun> FinishedRun()
    {
        await PlanAndWait("stamp");
        await RunScheduledAsync();
        return await OnlyRun();
    }

    /// <summary>A member may not read notes, so not change their runs either.</summary>
    protected async Task ShouldNeedReadPermission(string action, ScheduledRun run)
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));

        var p = await Preview(action, new { runId = run.Id });

        p.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        p.Body.GetProperty("details").GetProperty("permission").GetString().ShouldBe("notes.read");
    }

    /// <summary>
    /// Refused to a user outside the record's group, and to one in it whom <see cref="IManagesSchedule"/> leaves out. The
    /// answer says nothing about the run, whose state would not allow the action either.
    /// </summary>
    protected async Task ShouldNeedAccessToTheRecord(string action)
    {
        var id = await CreateGroupedNote("team:a");
        await Plan(new { subjectId = id, subjectType = "GroupedNote", noteId = id });
        var run = await OnlyRun();
        var managers = Factory.Services.GetRequiredService<GroupedNoteManagers>();
        managers.Ids.Add(id);
        (await PreviewAndExecute("cancel_scheduled_run", new { runId = run.Id })).execute.ShouldSucceed();
        managers.Ids.Clear();
        var (alice, bob) = (Factory.CreateUser("alice", Role.Member), Factory.CreateUser("bob", Role.Member));
        var groups = Factory.Services.GetRequiredService<TestAccessGroups>();
        groups.Set(alice, "team:a");
        groups.Set(bob, "team:b");

        SignInAs(bob);
        (await Preview(action, new { runId = run.Id })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        SignInAs(alice);
        (await Preview(action, new { runId = run.Id })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        managers.Ids.Add(id);
        (await Preview(action, new { runId = run.Id })).ShouldFailWith("schedule.run_state", HttpStatusCode.Conflict);
    }

    /// <summary>Changes the record between preview and execute.</summary>
    protected async Task ShouldGoStale(string action, ScheduledRun run)
    {
        var p = await Preview(action, new { runId = run.Id });
        (await PreviewAndExecute("fixture_edit_note", new { noteId = run.SubjectId, text = "other" })).execute.ShouldSucceed();

        (await Execute(action, new { runId = run.Id }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    protected async Task ShouldRefuseAnEmptyId(string action)
    {
        var p = await Preview(action, new { runId = Guid.Empty });

        p.ShouldFailWith("validation.failed");
        p.Body.GetProperty("details").GetProperty("fields")[0].GetProperty("field").GetString().ShouldBe("runId");
    }

    protected async Task ShouldNotFindAnUnknownRun(string action)
        => (await Preview(action, new { runId = Guid.NewGuid() })).ShouldFailWith("schedule.run_not_found", HttpStatusCode.NotFound);
}

/// <summary>Says whose planned runs a user may change: nobody's until a test adds one.</summary>
internal sealed class GroupedNoteManagers : IManagesSchedule
{
    public HashSet<string> Ids { get; } = [];

    public string SubjectType => "GroupedNote";

    public Task<IReadOnlySet<string>> Manageable(IReadOnlyCollection<string> subjectIds, ActionContext ctx)
        => Task.FromResult<IReadOnlySet<string>>(subjectIds.Where(Ids.Contains).ToHashSet());
}
