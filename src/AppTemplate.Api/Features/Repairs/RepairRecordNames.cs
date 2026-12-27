using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Repairs;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Repairs;

/// <summary>"Damp and mould, Flat 12". Never the tenant's own words.</summary>
public sealed class RepairRecordNames : IRecordNames
{
    public string AggregateType => nameof(Repair);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<RepairId> wanted = [.. ids.Select(RepairId.From)];
        return await db.Repairs.AsNoTracking()
            .Where(r => wanted.Contains(r.Id))
            .Join(db.Homes, r => r.HomeId, h => h.Id, (r, h) => new { r.Id, r.Category, h.Label })
            .ToDictionaryAsync(x => x.Id.Value, x => $"{RepairWords.Of(x.Category)}, {x.Label.Value}", ct);
    }
}
