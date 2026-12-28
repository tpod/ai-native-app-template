using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class SchedulePauseConfiguration : IEntityTypeConfiguration<SchedulePause>
{
    public void Configure(EntityTypeBuilder<SchedulePause> builder)
    {
        builder.ToTable("SchedulePauses");
        builder.HasKey(p => new { p.SubjectType, p.SubjectId });
        builder.Property(p => p.SubjectType).HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(p => p.SubjectId).HasMaxLength(ScheduledRun.NameMaxLength);
    }
}
