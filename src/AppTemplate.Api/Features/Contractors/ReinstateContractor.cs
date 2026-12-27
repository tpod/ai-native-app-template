using AppTemplate.Api.Actions;
using AppTemplate.Domain.Contractors;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record ReinstateContractorInput(Guid ContractorId);

[Action("reinstate_contractor", "Let a suspended contractor get new jobs again. Its certificates must still be valid for them. Warns contractor.unchanged when it is not suspended.", Permission = "contractors.manage")]
public sealed class ReinstateContractor : IMutation<ReinstateContractorInput, Contractor>
{
    public async Task<OneOf<Contractor, ContractorNotFound>> Load(ReinstateContractorInput input, ActionContext ctx)
        => await ContractorLookup.Find(input.ContractorId, ctx) is { } contractor ? contractor : new ContractorNotFound(ContractorId.From(input.ContractorId));

    public Task<OneOf<Success>> Apply(Contractor target, ReinstateContractorInput input, ActionContext ctx)
    {
        if (target.Status == ContractorStatus.Active)
        {
            ctx.Warn("contractor.unchanged", "The contractor is not suspended; nothing will change.");
        }

        return Task.FromResult(target.Reinstate());
    }

    public string Summarize(Contractor target, ReinstateContractorInput input) => $"Reinstate contractor '{target.Name.Value}'.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}
