using AppTemplate.Api.Data;

namespace AppTemplate.Api.Auth;

/// <summary>Reads what a user may see right now.</summary>
public sealed class RecordAccessLoader(AppDbContext db, IAccessGroups groups)
{
    public async Task<RecordAccess> ForAsync(CurrentUser user, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new RecordAccess(user, user.IsAdmin ? null : await groups.LoadAsync(db, user, ct));
    }

    /// <summary>Null when the user does not exist.</summary>
    public async Task<RecordAccess?> LoadAsync(CallerIdentity identity, CancellationToken ct)
        => await CallerAuthorization.LoadAsync(db, identity, ct) is { } user ? await ForAsync(user, ct) : null;
}
