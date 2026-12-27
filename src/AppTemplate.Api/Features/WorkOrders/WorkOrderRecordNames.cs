using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.WorkOrders;

/// <summary>"Dampco Ltd, Flat 12".</summary>
public sealed class WorkOrderRecordNames : IRecordNames
{
    public string AggregateType => nameof(WorkOrder);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<WorkOrderId> wanted = [.. ids.Select(WorkOrderId.From)];
        return await db.WorkOrders.AsNoTracking()
            .Where(w => wanted.Contains(w.Id))
            .Join(db.Homes, w => w.HomeId, h => h.Id, (w, h) => new { w.Id, w.ContractorId, h.Label })
            .Join(db.Contractors, x => x.ContractorId, c => c.Id, (x, c) => new { x.Id, x.Label, c.Name })
            .ToDictionaryAsync(x => x.Id.Value, x => $"{x.Name.Value}, {x.Label.Value}", ct);
    }
}
