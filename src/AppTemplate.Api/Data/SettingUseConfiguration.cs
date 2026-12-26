using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class SettingUseConfiguration : IEntityTypeConfiguration<SettingUse>
{
    /// <summary>The longest unit a setting may declare; <c>SettingCatalogValidator</c> refuses longer ones at startup.</summary>
    public const int UnitMaxLength = 50;

    public void Configure(EntityTypeBuilder<SettingUse> builder)
    {
        builder.ToTable("SettingUses");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedOnAdd();
        builder.Property(u => u.Name).IsRequired().HasMaxLength(SettingRecordConfiguration.NameMaxLength);
        builder.Property(u => u.Value).IsRequired().HasMaxLength(SettingEntryConfiguration.ValueMaxLength);
        builder.Property(u => u.Unit).IsRequired().HasMaxLength(UnitMaxLength);
        builder.Property(u => u.Level).IsRequired().HasMaxLength(SettingRecordConfiguration.LevelMaxLength);
        builder.HasIndex(u => u.ExecutionId);
    }
}
