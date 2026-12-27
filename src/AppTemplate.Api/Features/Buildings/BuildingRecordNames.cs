using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Buildings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Buildings;

public sealed class BuildingRecordNames : IRecordNames
{
    public string AggregateType => nameof(Building);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<BuildingId> wanted = [.. ids.Select(BuildingId.From)];
        return await db.Buildings.AsNoTracking().Where(b => wanted.Contains(b.Id)).ToDictionaryAsync(b => b.Id.Value, b => b.Name.Value, ct);
    }
}
