using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.WorkOrders;
using AppTemplate.Domain.Contractors;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Contractors;

public sealed record GetContractorInput(Guid ContractorId);

[Query("get_contractor", "Get one contractor with its certificates, also expired ones, the people who sign in for it and how many jobs it has open.", Permission = "contractors.read")]
public sealed class GetContractor : IQuery<GetContractorInput, ContractorDetailDto>
{
    public async Task<OneOf<ContractorDetailDto, ContractorNotFound>> Run(GetContractorInput input, ActionContext ctx)
    {
        var id = ContractorId.From(input.ContractorId);
        if (await ctx.Db.Contractors.AsNoTracking().Include(c => c.Certificates).Include(c => c.Users).AsSplitQuery()
                .FirstOrDefaultAsync(c => c.Id == id, ctx.CancellationToken) is not { } contractor)
        {
            return new ContractorNotFound(id);
        }

        var userIds = contractor.Users.Select(u => u.UserId).ToList();
        var users = await ctx.Db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .OrderBy(u => u.Name).ThenBy(u => u.Id)
            .Select(u => new ContractorUserDto(u.Id.Value, u.Name.Value))
            .ToListAsync(ctx.CancellationToken);
        return new ContractorDetailDto(
            contractor.Id.Value, contractor.Name.Value, contractor.Status, contractor.Version, CertificateDto.From(contractor.Certificates), users,
            await WorkOrderLookup.CountOpenJobs(contractor.Id, ctx));
    }
}
