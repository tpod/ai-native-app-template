using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>
/// Which access groups a user belongs to. Register your own when the app gets its first <see cref="IAccessGrouped"/>
/// aggregate; until then nobody is in any group, so only administrators see a grouped record.
/// Register it as a singleton: the open live update streams hold on to it.
/// </summary>
public interface IAccessGroups
{
    /// <summary>CLR names of the aggregate types whose changes can alter anyone's groups, such as <c>Team</c>.</summary>
    IReadOnlySet<string> ChangedBy { get; }

    /// <summary>Called on every request of a user who is not an administrator, so keep it to one small query.</summary>
    Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct);
}

/// <summary>The default: nobody is in any group.</summary>
internal sealed class NoAccessGroups : IAccessGroups
{
    public IReadOnlySet<string> ChangedBy { get; } = new HashSet<string>(StringComparer.Ordinal);

    public Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct)
        => Task.FromResult<IReadOnlySet<AccessGroup>>(new HashSet<AccessGroup>());
}
