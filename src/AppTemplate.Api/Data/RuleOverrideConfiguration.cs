using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class RuleOverrideConfiguration : IEntityTypeConfiguration<RuleOverride>
{
    public void Configure(EntityTypeBuilder<RuleOverride> builder)
    {
        builder.ToTable("RuleOverrides");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedOnAdd();
        builder.Property(o => o.RuleId).IsRequired().HasMaxLength(RuleOverride.RuleIdMaxLength);
        builder.Property(o => o.Statement).IsRequired();
        builder.Property(o => o.Message).IsRequired();
        builder.HasIndex(o => o.ExecutionId);
        builder.HasIndex(o => o.RuleId);
    }
}
