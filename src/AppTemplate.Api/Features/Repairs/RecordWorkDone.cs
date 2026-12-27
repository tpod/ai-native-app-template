using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

/// <param name="WorkOrderId">The job that is done. Leave it out when the work was done without one.</param>
public sealed record RecordWorkDoneInput(Guid RepairId, Guid? WorkOrderId = null);

[Action(
    "record_work_done",
    "Record that the work of an assessed repair is done. The tenant can then confirm it or open it again. Needed only for work without a work order: complete_work_order does it by itself. Changes nothing when it is done already.",
    Permission = "repairs.manage")]
public sealed class RecordWorkDone : IMutation<RecordWorkDoneInput, Repair>
{
    public async Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden, WorkOrderNotFound, WorkOrderNotDone>> Load(RecordWorkDoneInput input, ActionContext ctx)
    {
        var found = await RepairLookup.FindManaged(input.RepairId, ctx);
        if (!found.TryPickT0(out var repair, out var problem))
        {
            return problem.Match<OneOf<Repair, RepairNotFound, AuthRecordForbidden, WorkOrderNotFound, WorkOrderNotDone>>(
                notFound => notFound, forbidden => forbidden);
        }

        if (input.WorkOrderId is not { } workOrder)
        {
            return repair;
        }

        var orderId = WorkOrderId.From(workOrder);
        var status = await ctx.Db.WorkOrders.AsNoTracking()
            .Where(w => w.Id == orderId && w.RepairId == repair.Id)
            .Select(w => (WorkOrderStatus?)w.Status)
            .FirstOrDefaultAsync(ctx.CancellationToken);
        return status switch
        {
            null => new WorkOrderNotFound(orderId),
            WorkOrderStatus.Done => repair,
            _ => new WorkOrderNotDone(orderId),
        };
    }

    public Task<OneOf<Success, RepairWrongStatus, RepairHasOpenWorkOrders>> Apply(Repair target, RecordWorkDoneInput input, ActionContext ctx)
        => Task.FromResult(input.WorkOrderId is { } id ? target.FinishWorkOrder(WorkOrderId.From(id)) : target.FinishWork());

    public string Summarize(Repair target, RecordWorkDoneInput input)
        => input.WorkOrderId is null ? "Record that the work is done." : "Record that a job of the repair is done.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
