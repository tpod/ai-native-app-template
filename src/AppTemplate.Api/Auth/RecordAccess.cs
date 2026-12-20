using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>The one rule for "may this user see this record?": the type's read permission, and the record's access group.</summary>
/// <param name="User">Null for the system, which sees everything.</param>
/// <param name="Groups">The user's groups. Null when every group is visible: for the system and for administrators.</param>
public sealed record RecordAccess(CurrentUser? User, IReadOnlySet<AccessGroup>? Groups)
{
    public static RecordAccess System { get; } = new(null, null);

    /// <param name="group">The record's group, or null when the record has none.</param>
    public bool CanSeeGroup(string? group)
        => group is null || Groups is null || Groups.Contains(AccessGroup.FromTrusted(group));

    /// <param name="readPermission">The aggregate type's <see cref="ReadPermissionAttribute"/>; null means administrators only.</param>
    /// <param name="group">The record's group, or null when the record has none.</param>
    /// <param name="previousGroup">The group the record just left: its users must hear that it is gone.</param>
    public bool CanSee(string? readPermission, string? group, string? previousGroup = null)
        => (User is null || User.Can(readPermission))
            && (CanSeeGroup(group) || (previousGroup is not null && CanSeeGroup(previousGroup)));

    /// <summary>Whether both allow the same. The record's own equality compares the sets by reference.</summary>
    public bool SameAs(RecordAccess other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return User?.Id == other.User?.Id
            && SameSet(User?.Roles, other.User?.Roles)
            && SameSet(User?.Scopes, other.User?.Scopes)
            && SameSet(Groups, other.Groups);
    }

    private static bool SameSet<T>(IReadOnlySet<T>? a, IReadOnlySet<T>? b)
        => a is null || b is null ? a is null && b is null : a.SetEquals(b);
}
