using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Homes;

/// <summary>Everyone is in the group of their own, and an officer in the group of each of their buildings.</summary>
internal sealed class HousingAccessGroups : IAccessGroups
{
    public IReadOnlySet<string> ChangedBy { get; } = new HashSet<string>(StringComparer.Ordinal) { nameof(Building) };

    public async Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct)
    {
        var userId = user.Id;
        var buildings = await db.Buildings.AsNoTracking()
            .Where(b => b.Officers.Any(o => o.UserId == userId))
            .Select(b => b.Id)
            .ToListAsync(ct);
        return new HashSet<AccessGroup>([userId.ToAccessGroup(), .. buildings.Select(id => id.ToAccessGroup())]);
    }
}
