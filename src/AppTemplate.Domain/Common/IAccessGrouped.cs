namespace AppTemplate.Domain.Common;

/// <summary>
/// An aggregate root with access per record: only users in its <see cref="AccessGroup"/> may see or change it. Set the
/// group in the factory, and change it only in the domain method that moves the record.
/// </summary>
public interface IAccessGrouped
{
    AccessGroup AccessGroup { get; }
}
