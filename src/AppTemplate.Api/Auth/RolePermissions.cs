using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>
/// What each role may do. To add a role, add a <see cref="Role"/> member, the same member in
/// <see cref="Features.Users.UserRoleFilter"/> and one row here. A user with several roles
/// may do whatever any of them allows.
/// </summary>
public static class RolePermissions
{
    /// <summary><see cref="Role.Admin"/> has no row on purpose: it holds every permission, including ones added later.</summary>
    public static IReadOnlyDictionary<Role, IReadOnlySet<string>> Table { get; } = new Dictionary<Role, IReadOnlySet<string>>
    {
        [Role.Member] = new HashSet<string>(StringComparer.Ordinal)
        {
            "history.read", "rules.read", "settings.read", SettingPermissions.Change, "schedule.read", "schedule.manage", "agents.connect",
        },
        [Role.Viewer] = new HashSet<string>(StringComparer.Ordinal) { "history.read", "rules.read", "settings.read", "schedule.read", "agents.connect" },

        // example:start
        [Role.Officer] = new HashSet<string>(StringComparer.Ordinal)
        {
            "buildings.read", "homes.read", "homes.manage", "contractors.read", "repairs.read", "repairs.report", "repairs.manage",
            "work_orders.read", "work_orders.work", "work_orders.manage",
            "history.read", "rules.read", "settings.read", SettingPermissions.Change, "buildings.settings",
            "schedule.read", "schedule.manage", "agents.connect",
        },

        // Not history, for tenants and contractors: the reasons in it are notes of the staff.
        [Role.Tenant] = new HashSet<string>(StringComparer.Ordinal) { "homes.own", "repairs.read", "repairs.report" },
        [Role.Contractor] = new HashSet<string>(StringComparer.Ordinal) { "work_orders.read", "work_orders.work" },

        // example:end
    };

    public static bool Grants(IEnumerable<Role> roles, string permission)
        => roles.Any(r => r == Role.Admin || (Table.TryGetValue(r, out var granted) && granted.Contains(permission)));
}
