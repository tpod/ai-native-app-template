using AppTemplate.Api.Data;

namespace AppTemplate.Api.Features.History;

/// <summary>
/// What people call the records of one aggregate type, for a list that holds several types, such as <c>list_activity</c>.
/// A class in the Api project is found by itself. A type without one is shown without a name.
/// </summary>
public interface IRecordNames
{
    /// <summary>The aggregate's type name: <c>nameof(Project)</c>.</summary>
    string AggregateType { get; }

    /// <summary>
    /// The names of these records; leave out the ones that do not exist. The caller has already checked that the user may
    /// see them. Never return a secret, such as the path of a webhook's URL.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct);
}
