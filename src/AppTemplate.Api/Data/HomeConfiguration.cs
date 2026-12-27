using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class HomeConfiguration : IEntityTypeConfiguration<Home>
{
    public void Configure(EntityTypeBuilder<Home> builder)
    {
        builder.ToTable("Homes");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();
        builder.Property(h => h.Version).IsConcurrencyToken();
        builder.Property(h => h.Label).IsRequired().HasMaxLength(HomeLabel.MaxLength).IsCaseInsensitive();
        builder.HasIndex(h => new { h.BuildingId, h.Label }).IsUnique();
        builder.HasOne<Building>().WithMany().HasForeignKey(h => h.BuildingId).OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(h => h.DomainEvents);
        builder.HasMany(h => h.Tenancies).WithOne().HasForeignKey("HomeId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(h => h.Tenancies).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_tenancies");
    }
}

internal sealed class TenancyConfiguration : IEntityTypeConfiguration<Tenancy>
{
    public void Configure(EntityTypeBuilder<Tenancy> builder)
    {
        builder.ToTable("Tenancies");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.TenantId).OnDelete(DeleteBehavior.Restrict);
    }
}
