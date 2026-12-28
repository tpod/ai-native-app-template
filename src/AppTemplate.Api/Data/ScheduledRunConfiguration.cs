using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class ScheduledRunConfiguration : IEntityTypeConfiguration<ScheduledRun>
{
    public void Configure(EntityTypeBuilder<ScheduledRun> builder)
    {
        builder.ToTable("ScheduledRuns");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.SubjectType).IsRequired().HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(r => r.SubjectId).IsRequired().HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(r => r.Purpose).IsRequired().HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(r => r.OpenKey).HasMaxLength(3 * ScheduledRun.NameMaxLength + 2);
        builder.HasOne(r => r.PlannedBy).WithMany().HasForeignKey(r => r.PlannedByHistoryId).IsRequired().OnDelete(DeleteBehavior.Restrict);
        builder.Property(r => r.Action).IsRequired().HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(r => r.Input).IsRequired();
        builder.Property(r => r.Group).IsRequired().HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(r => r.Why).IsRequired().HasMaxLength(ScheduledRun.WhyMaxLength);
        builder.Property(r => r.DueRule).IsRequired().HasMaxLength(ScheduledRun.DueRuleMaxLength);
        builder.Property(r => r.TimeZone).HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Property(r => r.OnPause).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.State).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
        builder.Property(r => r.Attempts).IsConcurrencyToken();
        builder.Property(r => r.LastError).HasMaxLength(ScheduledRun.LastErrorMaxLength);
        builder.Property(r => r.LastErrorCode).HasMaxLength(ScheduledRun.NameMaxLength);
        builder.Ignore(r => r.IsOpen);

        // Nullable instead of filtered: EF then knows that a finished run frees the key, and updates it before it
        // inserts the next run of the same purpose.
        builder.HasIndex(r => r.OpenKey).IsUnique();
        builder.HasIndex(r => new { r.SubjectType, r.SubjectId });

        // The claim, then the group's limit.
        builder.HasIndex(r => new { r.Group, r.State, r.ReadyAt });
        builder.HasIndex(r => new { r.Group, r.FirstStartedAt });

        // Runs to try again. Behind a long queue of runs that never started, the claim would otherwise read all of those.
        builder.HasIndex(r => new { r.Group, r.ReadyAt }).HasFilter("\"State\" = 'Planned' AND \"FirstStartedAt\" IS NOT NULL");
    }
}
