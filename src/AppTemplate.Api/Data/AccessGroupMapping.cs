using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AppTemplate.Api.Data;

/// <summary>Maps and filters the access groups of every <see cref="IAccessGrouped"/> aggregate, so no configuration can forget them.</summary>
public static class AccessGroupMapping
{
    /// <summary>
    /// Call last, when every entity is in the model. The groups are one column: an array on Postgres, JSON on SQLite.
    /// </summary>
    public static void Apply(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        foreach (var type in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).Where(typeof(IAccessGrouped).IsAssignableFrom).ToList())
        {
            modelBuilder.Entity(type)
                .PrimitiveCollection<IReadOnlyList<AccessGroup>>(nameof(IAccessGrouped.AccessGroups))
                .IsRequired()
                .ElementType(e => e.HasConversion(new AccessGroupConverter()).HasMaxLength(AccessGroup.MaxLength).IsRequired());
        }
    }

    /// <summary>Only the records the caller may see: those in at least one of the caller's groups. Every query over a grouped aggregate needs it.</summary>
    public static IQueryable<T> VisibleTo<T>(this IQueryable<T> source, ActionContext ctx) where T : class, IAccessGrouped
    {
        ArgumentNullException.ThrowIfNull(ctx);
        return source.VisibleTo(ctx.Access);
    }

    public static IQueryable<T> VisibleTo<T>(this IQueryable<T> source, RecordAccess access) where T : class, IAccessGrouped
    {
        ArgumentNullException.ThrowIfNull(access);
        if (access.Groups is not { } groups)
        {
            return source;
        }

        // By name, because EF cannot translate a member of the interface.
        List<AccessGroup> visible = [.. groups];
        return source.Where(x => EF.Property<IReadOnlyList<AccessGroup>>(x, nameof(IAccessGrouped.AccessGroups)).Any(g => visible.Contains(g)));
    }

    private sealed class AccessGroupConverter() : ValueConverter<AccessGroup, string>(g => g.Value, v => AccessGroup.FromTrusted(v));
}
