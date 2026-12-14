using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

/// <summary>
/// How often a business rule refused an action, per channel and UTC day. A statistic, not business state and not a
/// record of who tried what. Only <see cref="RuleCountStore"/> writes it.
/// </summary>
public sealed class RuleRefusal
{
    // EF only.
    private RuleRefusal()
    {
        RuleId = null!;
        Action = null!;
        Channel = null!;
    }

    public string RuleId { get; init; }

    public string Action { get; init; }

    public string Channel { get; init; }

    public DateOnly Day { get; init; }

    public int Count { get; init; }
}

internal sealed class RuleRefusalConfiguration : IEntityTypeConfiguration<RuleRefusal>
{
    public void Configure(EntityTypeBuilder<RuleRefusal> builder)
    {
        builder.ToTable("RuleRefusals");
        builder.HasKey(r => new { r.RuleId, r.Action, r.Channel, r.Day });
        builder.Property(r => r.RuleId).HasMaxLength(RuleOverride.RuleIdMaxLength);
        builder.Property(r => r.Action).HasMaxLength(200);
        builder.Property(r => r.Channel).HasMaxLength(20);
    }
}
