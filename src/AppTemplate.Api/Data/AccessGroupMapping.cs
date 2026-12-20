using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Data;

/// <summary>Maps and filters the access group of every <see cref="IAccessGrouped"/> aggregate, so no configuration can forget it.</summary>
public static class AccessGroupMapping
{
    /// <summary>Call last, when every entity is in the model.</summary>
    public static void Apply(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        foreach (var type in modelBuilder.Model.GetEntityTypes().Select(e => e.ClrType).Where(typeof(IAccessGrouped).IsAssignableFrom).ToList())
        {
            var entity = modelBuilder.Entity(type);
            entity.Property<AccessGroup>(nameof(IAccessGrouped.AccessGroup)).IsRequired().HasMaxLength(AccessGroup.MaxLength);
            entity.HasIndex(nameof(IAccessGrouped.AccessGroup));
        }
    }

    /// <summary>Only the records the caller may see. Every query over a grouped aggregate needs it.</summary>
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
        return source.Where(x => visible.Contains(EF.Property<AccessGroup>(x, nameof(IAccessGrouped.AccessGroup))));
    }
}
