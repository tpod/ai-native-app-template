using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Users;

public sealed class UserRecordNames : IRecordNames
{
    public string AggregateType => nameof(User);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<UserId> wanted = [.. ids.Select(UserId.From)];
        return await db.Users.AsNoTracking().Where(u => wanted.Contains(u.Id)).ToDictionaryAsync(u => u.Id.Value, u => u.Name.Value, ct);
    }
}
