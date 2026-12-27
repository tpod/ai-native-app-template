using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Users;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record AddContractorUserInput(Guid ContractorId, Guid UserId);

[Action("add_contractor_user", "Let a user with the contractor role sign in for a contractor. They then see all its jobs, also earlier ones. Warns contractor.unchanged when they do already.", Permission = "contractors.manage")]
public sealed class AddContractorUser : IMutation<AddContractorUserInput, Contractor>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private User? _user;

    public async Task<OneOf<Contractor, ContractorNotFound, UserNotFound>> Load(AddContractorUserInput input, ActionContext ctx)
    {
        if (await ContractorLookup.Find(input.ContractorId, ctx) is not { } contractor)
        {
            return new ContractorNotFound(ContractorId.From(input.ContractorId));
        }

        _user = await UserLookup.Find(input.UserId, ctx);
        if (_user is null)
        {
            return new UserNotFound(UserId.From(input.UserId));
        }

        ctx.DependOn(_user); // their role decides
        return contractor;
    }

    public Task<OneOf<Success, UserRoleMissing>> Apply(Contractor target, AddContractorUserInput input, ActionContext ctx)
    {
        if (target.HasUser(_user!.Id))
        {
            ctx.Warn("contractor.unchanged", "The user signs in for this contractor already; nothing will change.");
        }

        return Task.FromResult(target.AddUser(_user));
    }

    public string Summarize(Contractor target, AddContractorUserInput input) => $"Let '{_user!.Name.Value}' sign in for '{target.Name.Value}'.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}
