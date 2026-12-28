using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Domain.Common.Scheduling;
using AppTemplate.Domain.Repairs;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Repairs;

/// <summary>Who may change the planned runs of a repair: the officers of its building, as with the repair itself.</summary>
public sealed class RepairSchedule : IManagesSchedule
{
    private const string Purpose = "close-unanswered-repair";

    public string SubjectType => nameof(Repair);

    public async Task<IReadOnlySet<string>> Manageable(IReadOnlyCollection<string> subjectIds, ActionContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        List<RepairId> ids = [.. subjectIds.Select(id => RepairId.From(Guid.Parse(id)))];
        var repairs = await ctx.Db.Repairs.AsNoTracking().Where(r => ids.Contains(r.Id)).Select(r => new { r.Id, r.BuildingId }).ToListAsync(ctx.CancellationToken);
        return repairs.Where(r => BuildingLookup.IsOfficerOf(r.BuildingId, ctx)).Select(r => r.Id.Value.ToString("D")).ToHashSet();
    }

    /// <summary>Closes a finished repair when the tenant does not answer in time.</summary>
    internal static async Task PlanClosing(Repair repair, RepairClock clock, ActionContext ctx)
    {
        var days = await RepairLookup.Setting(RepairSettings.AutoCloseDays, repair.BuildingId, ctx);
        await ctx.Schedule(repair, new CloseRepairInput(repair.Id.Value), new()
        {
            Purpose = Purpose,
            Due = Due.At(clock.EndOf(clock.Today.AddDays(days.Value)), days.Value == 1 ? "1 day after the work was done" : $"{days.Text} days after the work was done"),
            Why = "Nobody said that the problem is still there",
            Group = RepairSchedules.Closing,
            OnPause = OnPause.MoveDate,
        });
    }

    internal static Task CancelClosing(Repair repair, ActionContext ctx) => ctx.CancelRuns(repair, Purpose);
}
