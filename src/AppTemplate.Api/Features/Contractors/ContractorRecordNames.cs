using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Contractors;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Contractors;

public sealed class ContractorRecordNames : IRecordNames
{
    public string AggregateType => nameof(Contractor);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<ContractorId> wanted = [.. ids.Select(ContractorId.From)];
        return await db.Contractors.AsNoTracking().Where(c => wanted.Contains(c.Id)).ToDictionaryAsync(c => c.Id.Value, c => c.Name.Value, ct);
    }
}
