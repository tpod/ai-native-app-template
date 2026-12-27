using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Contractors;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record CreateContractorInput(string Name);

[Action("create_contractor", "Add a firm that does repairs. Names are unique, ignoring case. Record its certificates with add_certificate, and who signs in for it with add_contractor_user.", Permission = "contractors.manage")]
public sealed class CreateContractor : IMutation<CreateContractorInput, Contractor>
{
    public async Task<OneOf<Contractor, ContractorNameTaken, ValidationFailed>> Load(CreateContractorInput input, ActionContext ctx)
    {
        if (ContractorName.Create(input.Name).TryPickT1(out var badName, out var name))
        {
            return ValidationFailed.For("name", badName);
        }

        var holder = await ContractorLookup.FindNameHolder(name, ctx);
        if (Contractor.Create(ContractorId.From(ctx.NewId()), name, holder).TryPickT1(out var taken, out var contractor))
        {
            return taken;
        }

        ctx.Db.Contractors.Add(contractor);
        return contractor;
    }

    public Task<OneOf<Success>> Apply(Contractor target, CreateContractorInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(Contractor target, CreateContractorInput input) => $"Add contractor '{target.Name.Value}'.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}
