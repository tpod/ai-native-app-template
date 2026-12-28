using AppTemplate.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class AgentConnectionConfiguration : IEntityTypeConfiguration<AgentConnection>
{
    /// <summary>
    /// When the agent last called, kept by <see cref="AgentUsageStore"/>. A shadow property, because it is no business
    /// state: the aggregate does not know it, and no preview shows it.
    /// </summary>
    public const string LastUsedAt = "LastUsedAt";

    public void Configure(EntityTypeBuilder<AgentConnection> builder)
    {
        builder.ToTable("AgentConnections");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Version).IsConcurrencyToken();

        builder.Property(c => c.Name).IsRequired().HasMaxLength(AgentName.MaxLength).IsCaseInsensitive();
        builder.Property(c => c.Permissions).IsRequired();
        builder.Property<DateTimeOffset?>(LastUsedAt);
        builder.HasIndex(c => c.UserId);

        builder.Ignore(c => c.DomainEvents);
    }
}
