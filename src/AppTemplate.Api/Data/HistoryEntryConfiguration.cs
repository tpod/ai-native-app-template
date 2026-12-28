using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class HistoryEntryConfiguration : IEntityTypeConfiguration<HistoryEntry>
{
    public void Configure(EntityTypeBuilder<HistoryEntry> builder)
    {
        builder.ToTable("History");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedOnAdd();
        builder.Property(h => h.AggregateType).IsRequired().HasMaxLength(200);
        builder.Property(h => h.AggregateId).IsRequired().HasMaxLength(200);
        builder.Property(h => h.EventType).IsRequired().HasMaxLength(200);
        builder.Property(h => h.Payload).IsRequired();
        builder.Property(h => h.Action).IsRequired().HasMaxLength(200);
        builder.Property(h => h.Channel).IsRequired().HasMaxLength(20);
        builder.Property(h => h.Client).HasMaxLength(Actions.ActionCaller.ClientMaxLength);
        builder.Property(h => h.Reason).HasMaxLength(HistoryEntry.ReasonMaxLength);
        builder.Property(h => h.TraceId).HasMaxLength(64);

        // Unbounded: a record may have any number of groups.
        builder.Property(h => h.AccessGroups);
        builder.Property(h => h.PreviousAccessGroups);
        builder.Property(h => h.CauseKind).HasMaxLength(HistoryEntry.CauseKindMaxLength);
        builder.Property(h => h.CauseName).HasMaxLength(HistoryEntry.CauseTextMaxLength);
        builder.Property(h => h.CauseReference).HasMaxLength(HistoryEntry.CauseTextMaxLength);
        builder.Property(h => h.Step);
        builder.HasIndex(h => new { h.AggregateType, h.AggregateId, h.Id });
        builder.Property(h => h.AgentConnectionId); // no foreign key: history outlives everything
        builder.HasIndex(h => h.CorrelationId);
        builder.HasIndex(h => h.ExecutionId);
    }
}
