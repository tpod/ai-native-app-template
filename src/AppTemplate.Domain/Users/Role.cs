namespace AppTemplate.Domain.Users;

/// <summary>What a user is in this app. The Api's role table says what each role may do. Stored as text, so never rename a member.</summary>
public enum Role
{
    /// <summary>May do everything, including actions added later.</summary>
    Admin,
    Member,
    Viewer,
}
