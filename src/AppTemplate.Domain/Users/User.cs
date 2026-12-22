using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Users;

/// <summary>
/// A person or agent the app knows. The sign-in provider says who they are (<see cref="Logins"/>); the app says what
/// they may do (<see cref="Roles"/>).
/// </summary>
[ReadPermission("users.read")]
public sealed class User : AggregateRoot<UserId>
{
    private readonly List<UserLogin> _logins = [];
    private readonly List<UserRole> _roles = [];

    // EF only.
    private User() => Name = null!;

    private User(UserId id, UserName name, UserLogin login)
    {
        Id = id;
        Name = name;
        _logins.Add(login);
    }

    public UserName Name { get; private set; }

    public IReadOnlyList<UserLogin> Logins => _logins;

    public IReadOnlyList<UserRole> Roles => _roles;

    public bool HasRole(Role role) => _roles.Exists(r => r.Role == role);

    /// <summary>A new user has no roles, so it can do nothing until one is granted.</summary>
    /// <param name="currentHolderOfLogin">Id of the user this login belongs to, or null.</param>
    public static OneOf<User, UserLoginTaken> Register(
        UserId id, UserName name, LoginIssuer issuer, LoginSubject subject, UserId? currentHolderOfLogin)
    {
        if (currentHolderOfLogin is { } holder && holder != id)
        {
            return new UserLoginTaken(holder);
        }

        var user = new User(id, name, new UserLogin(issuer, subject));
        user.Raise(new UserRegistered(id.Value));
        return user;
    }

    /// <summary>The business rules that guard <see cref="GrantRole"/>, evaluated now.</summary>
    /// <param name="role">Null before a role is chosen; the rule that depends on it is then left out.</param>
    /// <param name="changer">Null when the system grants the role.</param>
    public RuleCheck CheckGrantRole(Role? role, RoleChanger? changer, DateTimeOffset now)
    {
        var self = UserRules.NoSelfGrant.When(
            now,
            broken: changer is { IsAdmin: false } && changer.Id == Id,
            "You are not an administrator, so you cannot grant a role to yourself.",
            "Ask an administrator to grant it; list_users with role [\"admin\"] shows who they are.");
        return role is { } chosen ? RuleCheck.Of(self, CheckAdminByAdmin(chosen, changer, now)) : RuleCheck.Of(self);
    }

    /// <param name="changer">Null when the system grants the role.</param>
    public OneOf<Success, RuleBlocked> GrantRole(Role role, RoleChanger? changer, DateTimeOffset now)
    {
        if (HasRole(role))
        {
            return new Success();
        }

        if (Enforce(CheckGrantRole(role, changer, now)) is { } blocked)
        {
            return blocked;
        }

        _roles.Add(new UserRole(role));
        Raise(new UserRoleGranted(Id.Value, NameOf(role)));
        return new Success();
    }

    /// <summary>The business rules that guard <see cref="RevokeRole"/>, evaluated now.</summary>
    /// <param name="otherAdmins">How many other users hold <see cref="Role.Admin"/>.</param>
    /// <param name="changer">Null when the system revokes the role.</param>
    public RuleCheck CheckRevokeRole(Role role, int otherAdmins, RoleChanger? changer, DateTimeOffset now)
    {
        var byUser = role == Role.Admin && changer is not null;
        return RuleCheck.Of(
            UserRules.TwoAdmins.When(
                now,
                broken: byUser && otherAdmins < UserRules.MinimumAdmins,
                $"This leaves {otherAdmins} administrator(s).",
                "Grant admin to another user first with grant_role."),
            UserRules.OwnAdminRole.When(
                now,
                broken: byUser && changer?.Id == Id,
                "This is your own admin role. You cannot give it back to yourself.",
                "Let another administrator revoke it."),
            CheckAdminByAdmin(role, changer, now));
    }

    /// <param name="otherAdmins">How many other users hold <see cref="Role.Admin"/>; without one the last admin stays.</param>
    /// <param name="changer">Null when the system revokes the role.</param>
    public OneOf<Success, UserLastAdmin, RuleBlocked> RevokeRole(Role role, int otherAdmins, RoleChanger? changer, DateTimeOffset now)
    {
        if (!HasRole(role))
        {
            return new Success();
        }

        if (role == Role.Admin && otherAdmins == 0)
        {
            return new UserLastAdmin(Id);
        }

        if (Enforce(CheckRevokeRole(role, otherAdmins, changer, now)) is { } blocked)
        {
            return blocked;
        }

        _roles.RemoveAll(r => r.Role == role);
        Raise(new UserRoleRevoked(Id.Value, NameOf(role)));
        return new Success();
    }

    private static RuleFinding CheckAdminByAdmin(Role role, RoleChanger? changer, DateTimeOffset now)
        => UserRules.AdminByAdmin.When(
            now,
            broken: role == Role.Admin && changer is { IsAdmin: false },
            "You are not an administrator, so you cannot grant or revoke the admin role.",
            "Ask an administrator; list_users with role [\"admin\"] shows who they are.");

    private static string NameOf(Role role) => role.ToString().ToLowerInvariant();
}
