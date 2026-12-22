using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Projects;

public sealed class ProjectRecordNames : IRecordNames
{
    public string AggregateType => nameof(Project);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<ProjectId> wanted = [.. ids.Select(ProjectId.From)];
        return await db.Projects.AsNoTracking().Where(p => wanted.Contains(p.Id)).ToDictionaryAsync(p => p.Id.Value, p => p.Name.Value, ct);
    }
}
