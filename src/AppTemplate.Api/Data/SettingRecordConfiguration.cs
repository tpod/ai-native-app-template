using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class SettingRecordConfiguration : IEntityTypeConfiguration<SettingRecord>
{
    /// <summary>Longer than any name a setting needs; the name is permanent, so leave room.</summary>
    public const int NameMaxLength = 100;

    public const int LevelMaxLength = 50;

    public void Configure(EntityTypeBuilder<SettingRecord> builder)
    {
        builder.ToTable("SettingRecords");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Version).IsConcurrencyToken();
        builder.Property(r => r.Name).IsRequired().HasMaxLength(NameMaxLength);
        builder.Property(r => r.Level).IsRequired().HasMaxLength(LevelMaxLength);

        // ScopeId is Guid.Empty for standard, never null, so the index is unique on both providers.
        builder.HasIndex(r => new { r.Name, r.Level, r.ScopeId }).IsUnique();

        builder.Ignore(r => r.DomainEvents);
        builder.HasMany(r => r.Entries).WithOne().HasForeignKey("RecordId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Entries).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_entries");
    }
}

internal sealed class SettingEntryConfiguration : IEntityTypeConfiguration<SettingEntry>
{
    /// <summary>Room for any canonical value of the shipped types.</summary>
    public const int ValueMaxLength = 100;

    public void Configure(EntityTypeBuilder<SettingEntry> builder)
    {
        builder.ToTable("SettingEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.Property(e => e.Value).HasMaxLength(ValueMaxLength);
        builder.Ignore(e => e.EffectiveStart);
    }
}
