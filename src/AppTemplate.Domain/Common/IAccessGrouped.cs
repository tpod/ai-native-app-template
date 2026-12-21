namespace AppTemplate.Domain.Common;

/// <summary>
/// An aggregate root with access per record: only users in at least one of its <see cref="AccessGroups"/> may see or change
/// it. Set the groups in the factory, and change them only in domain methods that raise an event, such as sharing,
/// unsharing or moving the record. Replace the list rather than changing it in place, and keep each group in it once.
/// </summary>
public interface IAccessGrouped
{
    /// <summary>The groups whose users may see the record. Empty: only administrators and the system see it.</summary>
    IReadOnlyList<AccessGroup> AccessGroups { get; }
}
