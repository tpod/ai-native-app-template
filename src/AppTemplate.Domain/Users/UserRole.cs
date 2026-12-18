namespace AppTemplate.Domain.Users;

/// <summary>A role a user holds.</summary>
public sealed class UserRole
{
    // EF only.
    private UserRole()
    {
    }

    internal UserRole(Role role) => Role = role;

    public Role Role { get; private set; }
}
