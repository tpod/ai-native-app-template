using AppTemplate.Domain.Users;

namespace AppTemplate.Domain.Contractors;

/// <summary>Someone who signs in for a contractor.</summary>
public sealed class ContractorUser
{
    // EF only.
    private ContractorUser()
    {
    }

    internal ContractorUser(UserId userId) => UserId = userId;

    public UserId UserId { get; private set; }
}
