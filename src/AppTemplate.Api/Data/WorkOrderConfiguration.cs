using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class WorkOrderConfiguration : IEntityTypeConfiguration<WorkOrder>
{
    public void Configure(EntityTypeBuilder<WorkOrder> builder)
    {
        builder.ToTable("WorkOrders");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Id).ValueGeneratedNever();
        builder.Property(w => w.Version).IsConcurrencyToken();
        builder.Property(w => w.Instructions).IsRequired().HasMaxLength(WorkInstructions.MaxLength);
        builder.Property(w => w.Estimate).IsRequired().HasPrecision(9, Estimate.Decimals);
        builder.Property(w => w.Status).HasConversion<string>().HasMaxLength(20);

        builder.HasOne<Repair>().WithMany().HasForeignKey(w => w.RepairId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Home>().WithMany().HasForeignKey(w => w.HomeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Building>().WithMany().HasForeignKey(w => w.BuildingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Contractor>().WithMany().HasForeignKey(w => w.ContractorId).OnDelete(DeleteBehavior.Restrict);

        builder.Ignore(w => w.DomainEvents);
        builder.Ignore(w => w.IsOpen);
    }
}
