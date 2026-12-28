using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>The one rule for "may this user see this record?": the type's read permission, and the record's access groups (any one is enough).</summary>
/// <param name="User">Null for the system, which sees everything.</param>
/// <param name="Groups">The user's groups. Null when every group is visible: for the system and for administrators.</param>
public sealed record RecordAccess(CurrentUser? User, IReadOnlySet<AccessGroup>? Groups)
{
    public static RecordAccess System { get; } = new(null, null);

    /// <summary>Whether the user is in this group, for an action that puts a record into it.</summary>
    /// <param name="group">The group, or null when there is none to check.</param>
    public bool CanSeeGroup(string? group)
        => group is null || Groups is null || Groups.Contains(AccessGroup.FromTrusted(group));

    /// <summary>Whether the user is in at least one of a record's groups. A record without groups is for administrators and the system.</summary>
    public bool CanSeeAny(IEnumerable<AccessGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return Groups is null || groups.Any(Groups.Contains);
    }

    /// <param name="groups">The record's groups as history stores them (<see cref="AccessGroupList"/>), or null when its type has none.</param>
    public bool CanSeeGroups(string? groups) => groups is null || CanSeeAny(AccessGroupList.Parse(groups));

    /// <param name="readPermission">The aggregate type's <see cref="ReadPermissionAttribute"/>; null means administrators only.</param>
    /// <param name="groups">The record's groups as history stores them (<see cref="AccessGroupList"/>), or null when its type has none.</param>
    /// <param name="previousGroups">The groups the record had before this change: their users must hear that it is gone.</param>
    public bool CanSee(string? readPermission, string? groups, string? previousGroups = null)
        => (User is null || User.Can(readPermission))
            && (CanSeeGroups(groups) || (previousGroups is not null && CanSeeGroups(previousGroups)));

    /// <summary>Whether both allow the same. The record's own equality compares the sets by reference.</summary>
    public bool SameAs(RecordAccess other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return User?.Id == other.User?.Id
            && SameSet(User?.Roles, other.User?.Roles)
            && SameSet(User?.Scopes, other.User?.Scopes)
            && User?.Agent?.ConnectionId == other.User?.Agent?.ConnectionId
            && SameSet(User?.Agent?.Permissions, other.User?.Agent?.Permissions)
            && SameSet(Groups, other.Groups);
    }

    private static bool SameSet<T>(IReadOnlySet<T>? a, IReadOnlySet<T>? b)
        => a is null || b is null ? a is null && b is null : a.SetEquals(b);
}
