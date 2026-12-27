using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Users;

[Error("user.not_found", ErrorKind.NotFound, "User not found")]
public sealed record UserNotFound(UserId UserId) : AppError
{
    public override string Message => $"User {UserId.Value} does not exist.";
    public override string Suggestion => "Check the id; search list_users for the user's name to find the id.";
    public override object? Details => new { userId = UserId.Value };
}

[Error("user.login_taken", ErrorKind.Conflict, "Login already belongs to a user")]
public sealed record UserLoginTaken(UserId ExistingUserId) : AppError
{
    public override string Message => "A user with this issuer and subject already exists.";
    public override string Suggestion => "Use the existing user; details.existingUserId is their id.";
    public override object? Details => new { existingUserId = ExistingUserId.Value };
}

[Error("user.role_missing", ErrorKind.Conflict, "User does not have the role")]
public sealed record UserRoleMissing(UserId UserId, Role Role) : AppError
{
    private string RoleName => Role.ToString().ToLowerInvariant();

    public override string Message => $"User {UserId.Value} does not have the {RoleName} role, which this needs.";
    public override string Suggestion => $"Choose someone who has it, or ask an administrator to grant {RoleName} with grant_role first.";
    public override object? Details => new { userId = UserId.Value, role = RoleName };
}

[Error("user.last_admin", ErrorKind.Conflict, "Last administrator")]
public sealed record UserLastAdmin(UserId UserId) : AppError
{
    public override string Message => $"User {UserId.Value} is the only administrator, so the admin role cannot be revoked.";
    public override string Suggestion => "Grant admin to another user first, then revoke this one.";
    public override object? Details => new { userId = UserId.Value };
}
