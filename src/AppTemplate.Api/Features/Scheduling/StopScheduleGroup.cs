using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Domain.Scheduling;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="Group">The name of the group, from <c>list_schedule_groups</c>.</param>
public sealed record StopScheduleGroupInput(string Group);

[Action(
    "stop_schedule_group",
    "Emergency stop: no planned run of this group starts until release_schedule_group. Runs that are executing finish, and no date changes. "
    + "What becomes due meanwhile waits. To pause what is planned for one record, use pause_schedule.",
    Permission = SchedulePermissions.Control,
    Destructive = true)]
public sealed class StopScheduleGroup(ScheduleCatalog catalog) : IMutation<StopScheduleGroupInput, ScheduleGroupState>
{
    private LoadedGroup _loaded = null!;

    public async Task<OneOf<ScheduleGroupState, ScheduleGroupNotFound>> Load(StopScheduleGroupInput input, ActionContext ctx)
        => (await ScheduleGroupLookup.Load(input.Group, catalog, ctx)).MapT0(loaded =>
        {
            _loaded = loaded;
            return loaded.State;
        });

    public Task<OneOf<Success>> Apply(ScheduleGroupState target, StopScheduleGroupInput input, ActionContext ctx)
    {
        target.Stop(ctx.Time.GetUtcNow());
        if (!_loaded.IsStored)
        {
            ctx.Db.Add(target);
        }

        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(ScheduleGroupState target, StopScheduleGroupInput input)
        => target.Stopped
            ? $"'{_loaded.Group.Label}' is stopped already; nothing changes."
            : $"Stop '{_loaded.Group.Label}': none of its planned runs starts until somebody releases it.";

    public object ToResult(ScheduleGroupState target) => ScheduleGroupStateDto.From(target);
}
