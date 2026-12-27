using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Contractors;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Homes;

/// <summary>Everyone is in the group of their own, an officer in the group of each of their buildings, and a contractor's user in that of the firm.</summary>
internal sealed class HousingAccessGroups : IAccessGroups
{
    public IReadOnlySet<string> ChangedBy { get; } = new HashSet<string>(StringComparer.Ordinal) { nameof(Building), nameof(Contractor) };

    public async Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct)
    {
        var userId = user.Id;
        var buildings = await db.Buildings.AsNoTracking()
            .Where(b => b.Officers.Any(o => o.UserId == userId))
            .Select(b => b.Id)
            .ToListAsync(ct);
        var contractors = await db.Contractors.AsNoTracking()
            .Where(c => c.Users.Any(u => u.UserId == userId))
            .Select(c => c.Id)
            .ToListAsync(ct);
        return new HashSet<AccessGroup>(
            [userId.ToAccessGroup(), .. buildings.Select(id => id.ToAccessGroup()), .. contractors.Select(id => id.ToAccessGroup())]);
    }
}
