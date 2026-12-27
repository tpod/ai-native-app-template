using AppTemplate.Api.Actions;
using AppTemplate.Domain.Contractors;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Contractors;

/// <summary>Database reads shared by the actions on contractors.</summary>
internal static class ContractorLookup
{
    /// <summary>The tracked contractor with this id, certificates and users included, or null.</summary>
    public static Task<Contractor?> Find(Guid id, ActionContext ctx)
    {
        var contractorId = ContractorId.From(id);
        return ctx.Db.Contractors
            .Include(c => c.Certificates).Include(c => c.Users).AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == contractorId, ctx.CancellationToken);
    }

    /// <summary>The id of the contractor that holds this name, or null. The column ignores case.</summary>
    public static Task<ContractorId?> FindNameHolder(ContractorName name, ActionContext ctx)
        => ctx.Db.Contractors.Where(c => c.Name == name).Select(c => (ContractorId?)c.Id).FirstOrDefaultAsync(ctx.CancellationToken);
}
