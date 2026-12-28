using AppTemplate.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class ScheduleGroupStateConfiguration : IEntityTypeConfiguration<ScheduleGroupState>
{
    public void Configure(EntityTypeBuilder<ScheduleGroupState> builder)
    {
        builder.ToTable("ScheduleGroupStates");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Version).IsConcurrencyToken();
        builder.Property(s => s.Name).IsRequired().HasMaxLength(ScheduledRun.NameMaxLength);
        builder.HasIndex(s => s.Name).IsUnique();
        builder.Ignore(s => s.DomainEvents);
    }
}
