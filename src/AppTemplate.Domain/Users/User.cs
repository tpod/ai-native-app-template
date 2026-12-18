using AppTemplate.Domain.Common;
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

    public OneOf<Success> GrantRole(Role role)
    {
        if (!HasRole(role))
        {
            _roles.Add(new UserRole(role));
            Raise(new UserRoleGranted(Id.Value, NameOf(role)));
        }

        return new Success();
    }

    /// <param name="anotherAdminExists">Whether some other user holds <see cref="Role.Admin"/>; without one the last admin stays.</param>
    public OneOf<Success, UserLastAdmin> RevokeRole(Role role, bool anotherAdminExists)
    {
        if (!HasRole(role))
        {
            return new Success();
        }

        if (role == Role.Admin && !anotherAdminExists)
        {
            return new UserLastAdmin(Id);
        }

        _roles.RemoveAll(r => r.Role == role);
        Raise(new UserRoleRevoked(Id.Value, NameOf(role)));
        return new Success();
    }

    private static string NameOf(Role role) => role.ToString().ToLowerInvariant();
}
