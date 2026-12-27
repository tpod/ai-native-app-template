namespace AppTemplate.Domain.Users;

/// <summary>What a user is in this app. The Api's role table says what each role may do. Stored as text, so never rename a member.</summary>
public enum Role
{
    /// <summary>May do everything, including actions added later.</summary>
    Admin,
    Member,
    Viewer,

    // example:start
    /// <summary>Looks after buildings: their homes, tenants and repairs.</summary>
    Officer,

    /// <summary>Rents a home.</summary>
    Tenant,

    /// <summary>Works for a firm that does repairs.</summary>
    Contractor,

    // example:end
}
