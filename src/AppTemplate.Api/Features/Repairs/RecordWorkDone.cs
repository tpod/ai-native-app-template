using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Repairs;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Repairs;

public sealed record RecordWorkDoneInput(Guid RepairId);

[Action(
    "record_work_done",
    "Record that the work of an assessed repair is done. The tenant can then confirm it or open it again. Changes nothing when it is done already.",
    Permission = "repairs.manage")]
public sealed class RecordWorkDone : IMutation<RecordWorkDoneInput, Repair>
{
    public Task<OneOf<Repair, RepairNotFound, AuthRecordForbidden>> Load(RecordWorkDoneInput input, ActionContext ctx) => RepairLookup.FindManaged(input.RepairId, ctx);

    public Task<OneOf<Success, RepairWrongStatus>> Apply(Repair target, RecordWorkDoneInput input, ActionContext ctx) => Task.FromResult(target.FinishWork());

    public string Summarize(Repair target, RecordWorkDoneInput input) => "Record that the work is done.";

    public object ToResult(Repair target) => RepairDto.From(target);
}
