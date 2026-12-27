using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Homes;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Homes;

/// <summary>"Flat 12, Mill House".</summary>
public sealed class HomeRecordNames : IRecordNames
{
    public string AggregateType => nameof(Home);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<HomeId> wanted = [.. ids.Select(HomeId.From)];
        return await db.Homes.AsNoTracking()
            .Where(h => wanted.Contains(h.Id))
            .Join(db.Buildings, h => h.BuildingId, b => b.Id, (h, b) => new { h.Id, h.Label, b.Name })
            .ToDictionaryAsync(x => x.Id.Value, x => $"{x.Label.Value}, {x.Name.Value}", ct);
    }
}
