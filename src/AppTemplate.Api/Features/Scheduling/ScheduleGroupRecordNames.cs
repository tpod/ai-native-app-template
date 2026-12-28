using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Scheduling;

public sealed class ScheduleGroupRecordNames(ScheduleCatalog catalog) : IRecordNames
{
    public string AggregateType => nameof(ScheduleGroupState);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<ScheduleGroupStateId> wanted = [.. ids.Select(ScheduleGroupStateId.From)];
        var states = await db.ScheduleGroupStates.AsNoTracking().Where(s => wanted.Contains(s.Id)).Select(s => new { s.Id, s.Name }).ToListAsync(ct);
        return states.ToDictionary(s => s.Id.Value, s => catalog.FindGroup(s.Name)?.Label ?? s.Name);
    }
}
