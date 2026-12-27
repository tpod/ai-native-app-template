using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class RepairConfiguration : IEntityTypeConfiguration<Repair>
{
    public const string RepairId = "RepairId";

    public void Configure(EntityTypeBuilder<Repair> builder)
    {
        builder.ToTable("Repairs");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Version).IsConcurrencyToken();
        builder.Property(r => r.Category).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.Description).IsRequired().HasMaxLength(RepairDescription.MaxLength);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Urgency).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Outcome).HasConversion<string>().HasMaxLength(30);
        builder.Property(r => r.Findings).HasMaxLength(InvestigationFindings.MaxLength);
        builder.Property(r => r.DueFor).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Home>().WithMany().HasForeignKey(r => r.HomeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Building>().WithMany().HasForeignKey(r => r.BuildingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(r => r.DomainEvents);
        builder.HasMany(r => r.OpenWorkOrders).WithOne().HasForeignKey(RepairId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.OpenWorkOrders).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_openWorkOrders");
    }
}

/// <remarks>Without a foreign key to the work order: both rows are new in one save, and each would need the other first.</remarks>
internal sealed class OpenWorkOrderConfiguration : IEntityTypeConfiguration<OpenWorkOrder>
{
    public void Configure(EntityTypeBuilder<OpenWorkOrder> builder)
    {
        builder.ToTable("RepairOpenWorkOrders");
        builder.Property<RepairId>(RepairConfiguration.RepairId);
        builder.HasKey(RepairConfiguration.RepairId, nameof(OpenWorkOrder.WorkOrderId));
    }
}
