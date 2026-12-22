using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AppTemplate.Api.Data;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).ValueGeneratedNever();
        builder.Property(u => u.Version).IsConcurrencyToken();
        builder.Property(u => u.Name).IsRequired().HasMaxLength(UserName.MaxLength).IsCaseInsensitive();

        builder.Ignore(u => u.DomainEvents);
        builder.HasMany(u => u.Logins).WithOne().HasForeignKey(UserLoginConfiguration.UserId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.Logins).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_logins");
        builder.HasMany(u => u.Roles).WithOne().HasForeignKey(UserRoleConfiguration.UserId).IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(u => u.Roles).UsePropertyAccessMode(PropertyAccessMode.Field).HasField("_roles");
    }
}

internal sealed class UserLoginConfiguration : IEntityTypeConfiguration<UserLogin>
{
    public const string UserId = "UserId";

    public void Configure(EntityTypeBuilder<UserLogin> builder)
    {
        builder.ToTable("UserLogins");

        // The key makes the pair unique, so one login can never belong to two users.
        builder.HasKey(l => new { l.Issuer, l.Subject });
        builder.Property(l => l.Issuer).HasMaxLength(LoginIssuer.MaxLength);
        builder.Property(l => l.Subject).HasMaxLength(LoginSubject.MaxLength);
        builder.Property<UserId>(UserId);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public const string UserId = "UserId";

    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles");
        builder.Property<UserId>(UserId);
        builder.HasKey(UserId, nameof(UserRole.Role));
        builder.Property(r => r.Role).HasConversion<string>().HasMaxLength(20);
    }
}
