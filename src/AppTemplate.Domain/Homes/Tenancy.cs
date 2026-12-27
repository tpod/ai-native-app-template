using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;

namespace AppTemplate.Domain.Homes;

/// <summary>The time one person lives, or lived, in a home.</summary>
public sealed class Tenancy : Entity<TenancyId>
{
    // EF only.
    private Tenancy()
    {
    }

    internal Tenancy(TenancyId id, UserId tenantId, DateOnly from)
    {
        Id = id;
        TenantId = tenantId;
        From = from;
    }

    public UserId TenantId { get; private set; }

    public DateOnly From { get; private set; }

    /// <summary>The last day. Null while they live there.</summary>
    public DateOnly? To { get; private set; }

    internal void End(DateOnly to) => To = to;
}
