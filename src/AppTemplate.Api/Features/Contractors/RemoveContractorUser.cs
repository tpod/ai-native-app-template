using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Users;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record RemoveContractorUserInput(Guid ContractorId, Guid UserId);

[Action("remove_contractor_user", "Stop a user signing in for a contractor. They lose access to its jobs at once; their role stays. Warns contractor.unchanged when they are not one of its users.", Destructive = true, Permission = "contractors.manage")]
public sealed class RemoveContractorUser : IMutation<RemoveContractorUserInput, Contractor>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private User? _user;

    public async Task<OneOf<Contractor, ContractorNotFound, UserNotFound>> Load(RemoveContractorUserInput input, ActionContext ctx)
    {
        if (await ContractorLookup.Find(input.ContractorId, ctx) is not { } contractor)
        {
            return new ContractorNotFound(ContractorId.From(input.ContractorId));
        }

        _user = await UserLookup.Find(input.UserId, ctx);
        return _user is null ? new UserNotFound(UserId.From(input.UserId)) : contractor;
    }

    public Task<OneOf<Success>> Apply(Contractor target, RemoveContractorUserInput input, ActionContext ctx)
    {
        if (!target.HasUser(_user!.Id))
        {
            ctx.Warn("contractor.unchanged", "The user does not sign in for this contractor; nothing will change.");
        }

        return Task.FromResult(target.RemoveUser(_user.Id));
    }

    public string Summarize(Contractor target, RemoveContractorUserInput input) => $"Stop '{_user!.Name.Value}' signing in for '{target.Name.Value}'.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}
