using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

public enum ScheduledRunSort
{
    /// <summary>The nearest date first. Runs that are done or cancelled come last.</summary>
    Due,
}

public enum RunDueFilter
{
    Overdue,
    Upcoming,

    /// <summary>Waits for no date: it is finished, paused or needs attention.</summary>
    None,
}

/// <param name="SubjectType">Only runs about records of this type, e.g. <c>User</c>. Case-insensitive.</param>
/// <param name="SubjectId">Only runs about this record.</param>
/// <param name="Group">Only runs of these schedule groups, by name.</param>
public sealed record ListScheduledRunsInput(
    string? SubjectType = null,
    string? SubjectId = null,
    IReadOnlyList<string>? Group = null,
    IReadOnlyList<RunState>? State = null,
    IReadOnlyList<RunDueFilter>? Due = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    ScheduledRunSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<ScheduledRunSort>;

[Query(
    "list_scheduled_runs",
    "List the actions that are planned for a later time, for the records the caller may read, the nearest date first: what will run, when, and why then. "
    + "state [\"needs_attention\"] shows the runs that could not proceed and wait for a person, with the error; due [\"overdue\"] those that are late. "
    + "Search matches part of the action, the purpose or the reason.",
    Permission = "schedule.read")]
public sealed class ListScheduledRuns(ScheduleCatalog catalog, IEnumerable<IRecordNames> recordNames, IEnumerable<IManagesSchedule> managers)
    : IQuery<ListScheduledRunsInput, Page<ScheduledRunDto>>
{
    public async Task<OneOf<Page<ScheduledRunDto>, UnknownAggregateType, AuthForbidden>> Run(ListScheduledRunsInput input, ActionContext ctx)
    {
        List<Type> types;
        if (input.SubjectType is { } name)
        {
            if (!AggregateTypes.FindReadable(ctx, name).TryPickT0(out var type, out var error))
            {
                return error.Match<OneOf<Page<ScheduledRunDto>, UnknownAggregateType, AuthForbidden>>(unknown => unknown, forbidden => forbidden);
            }

            types = [type];
        }
        else
        {
            types = AggregateTypes.AllReadable(ctx);
        }

        var runs = HistoryVisibility.VisibleRuns(ctx, types);
        if (input.SubjectId is { } subjectId)
        {
            var id = Guid.TryParse(subjectId, out var guid) ? guid.ToString("D") : subjectId;
            runs = runs.Where(r => r.SubjectId == id);
        }

        if (input.Group is { Count: > 0 } groups)
        {
            runs = runs.Where(r => groups.Contains(r.Group));
        }

        var page = await ListAt(ctx.Time.GetUtcNow()).ToPage(
            runs,
            input,
            r => new Row(
                r.Id, r.SubjectType, r.SubjectId, r.Action, r.InputVersion, r.Purpose, r.Why, r.DueAt, r.DueRule, r.ReadyAt, r.Group, r.State,
                r.OnPause, r.PausedAt, r.Failures, r.LastErrorCode, r.LastError, r.CompletedAt),
            ctx.CancellationToken);
        List<(string, string)> subjects = [.. page.Items.Select(r => (r.SubjectType, r.SubjectId))];
        var names = await HistoryEntryDtos.NamesOfAsync(subjects, ctx, recordNames);
        var manageable = await ScheduledRunLookup.ManageableAsync(subjects, ctx, managers);
        return new Page<ScheduledRunDto>([.. page.Items.Select(r => ToDto(r, names, manageable))], page.Total, page.Counts);
    }

    private ScheduledRunDto ToDto(Row r, Dictionary<(string, string), string> names, HashSet<(string, string)> manageable) => new(
        r.Id, r.SubjectType, r.SubjectId, names.GetValueOrDefault((r.SubjectType, r.SubjectId)), r.Action, r.Purpose, r.Why, r.DueAt, r.DueRule,
        r.State == RunState.Planned && r.ReadyAt != r.DueAt ? r.ReadyAt : null,
        r.Group, r.State, r.OnPause, r.PausedAt, r.Failures, r.LastErrorCode, r.LastError,
        CanRun: catalog.ObstacleOf(r.Action, r.InputVersion, r.Group) is null,
        CanManage: manageable.Contains((r.SubjectType, r.SubjectId)),
        r.CompletedAt);

    /// <summary>Not a static field, as in other lists: what is overdue depends on the moment.</summary>
    private static ListDefinition<ScheduledRun, ListScheduledRunsInput, ScheduledRunSort> ListAt(DateTimeOffset now)
        => ListDefinition.For<ScheduledRun, ListScheduledRunsInput, ScheduledRunSort>(r => r.Id)
            .Search(r => r.Action, r => r.Purpose, r => r.Why)
            .Filter(i => i.State, r => r.State)
            .Filter(
                i => i.Due,
                r => r.State != RunState.Planned ? RunDueFilter.None
                    : r.DueAt <= now ? RunDueFilter.Overdue
                    : RunDueFilter.Upcoming)
            .SortNullsLast(ScheduledRunSort.Due, r => r.CompletedAt == null ? r.DueAt : (DateTimeOffset?)null)
            .Build();

    /// <summary>What the database returns: never the input.</summary>
    private sealed record Row(
        Guid Id, string SubjectType, string SubjectId, string Action, int InputVersion, string Purpose, string Why, DateTimeOffset DueAt, string DueRule,
        DateTimeOffset ReadyAt, string Group, RunState State, Domain.Common.Scheduling.OnPause OnPause, DateTimeOffset? PausedAt, int Failures, string? LastErrorCode, string? LastError,
        DateTimeOffset? CompletedAt);
}
