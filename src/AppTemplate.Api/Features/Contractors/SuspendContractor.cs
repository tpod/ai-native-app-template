using AppTemplate.Api.Actions;
using AppTemplate.Domain.Contractors;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record SuspendContractorInput(Guid ContractorId);

[Action("suspend_contractor", "Stop giving a contractor new jobs. The jobs it has go on. Undo it with reinstate_contractor. Warns contractor.unchanged when it is suspended already.", Destructive = true, Permission = "contractors.manage")]
public sealed class SuspendContractor : IMutation<SuspendContractorInput, Contractor>
{
    public async Task<OneOf<Contractor, ContractorNotFound>> Load(SuspendContractorInput input, ActionContext ctx)
        => await ContractorLookup.Find(input.ContractorId, ctx) is { } contractor ? contractor : new ContractorNotFound(ContractorId.From(input.ContractorId));

    public Task<OneOf<Success>> Apply(Contractor target, SuspendContractorInput input, ActionContext ctx)
    {
        if (target.Status == ContractorStatus.Suspended)
        {
            ctx.Warn("contractor.unchanged", "The contractor is suspended already; nothing will change.");
        }

        return Task.FromResult(target.Suspend());
    }

    public string Summarize(Contractor target, SuspendContractorInput input) => $"Suspend contractor '{target.Name.Value}'.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}
