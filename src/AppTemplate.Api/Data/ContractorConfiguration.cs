using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class ContractorConfiguration : IEntityTypeConfiguration<Contractor>
{
    public const string ContractorId = "ContractorId";

    public void Configure(EntityTypeBuilder<Contractor> builder)
    {
        builder.ToTable("Contractors");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Version).IsConcurrencyToken();
        builder.Property(c => c.Name).IsRequired().HasMaxLength(ContractorName.MaxLength).IsCaseInsensitive();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);

        // Two requests at the same moment both find the name free; the index lets one of them win.
        builder.HasIndex(c => c.Name).IsUnique();

        builder.Ignore(c => c.DomainEvents);
        builder.HasMany(c => c.Certificates).WithOne().HasForeignKey(ContractorId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Certificates).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_certificates");
        builder.HasMany(c => c.Users).WithOne().HasForeignKey(ContractorId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Users).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_users");
    }
}

internal sealed class CertificateConfiguration : IEntityTypeConfiguration<Certificate>
{
    public void Configure(EntityTypeBuilder<Certificate> builder)
    {
        builder.ToTable("Certificates");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Reference).IsRequired().HasMaxLength(CertificateReference.MaxLength);
    }
}

internal sealed class ContractorUserConfiguration : IEntityTypeConfiguration<ContractorUser>
{
    public void Configure(EntityTypeBuilder<ContractorUser> builder)
    {
        builder.ToTable("ContractorUsers");
        builder.Property<ContractorId>(ContractorConfiguration.ContractorId);
        builder.HasKey(ContractorConfiguration.ContractorId, nameof(ContractorUser.UserId));

        // Every request of a contractor asks which firms are theirs.
        builder.HasIndex(u => u.UserId);
        builder.HasOne<User>().WithMany().HasForeignKey(u => u.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
