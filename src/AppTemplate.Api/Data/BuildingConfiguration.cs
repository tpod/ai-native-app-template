using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> builder)
    {
        builder.ToTable("Buildings");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();
        builder.Property(b => b.Version).IsConcurrencyToken();
        builder.Property(b => b.Name).IsRequired().HasMaxLength(BuildingName.MaxLength).IsCaseInsensitive();
        builder.Property(b => b.Address).IsRequired().HasMaxLength(BuildingAddress.MaxLength);
        builder.Property(b => b.Status).HasConversion<string>().HasMaxLength(20);

        // Two requests at the same moment both find the name free; the index lets one of them win.
        builder.HasIndex(b => b.Name).IsUnique().HasFilter($"\"Status\" = '{nameof(BuildingStatus.Active)}'");

        builder.Ignore(b => b.DomainEvents);
        builder.HasMany(b => b.Officers).WithOne().HasForeignKey(BuildingOfficerConfiguration.BuildingId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(b => b.Officers).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_officers");
    }
}

internal sealed class BuildingOfficerConfiguration : IEntityTypeConfiguration<BuildingOfficer>
{
    public const string BuildingId = "BuildingId";

    public void Configure(EntityTypeBuilder<BuildingOfficer> builder)
    {
        builder.ToTable("BuildingOfficers");
        builder.Property<BuildingId>(BuildingId);
        builder.HasKey(BuildingId, nameof(BuildingOfficer.UserId));

        // Every request of an officer asks which buildings are theirs.
        builder.HasIndex(o => o.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(o => o.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
