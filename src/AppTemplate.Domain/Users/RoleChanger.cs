namespace AppTemplate.Domain.Users;

/// <summary>The user who grants or revokes a role, for the rules about them.</summary>
public sealed record RoleChanger(UserId Id, bool IsAdmin);
