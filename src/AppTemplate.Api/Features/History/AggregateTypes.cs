using System.Reflection;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <summary>Resolves the aggregate type names that callers pass to the generic queries.</summary>
internal static class AggregateTypes
{
    /// <summary>The aggregate root in the model with this type name, ignoring case.</summary>
    public static OneOf<Type, UnknownAggregateType> Find(AppDbContext db, string name)
    {
        List<Type> known = [.. db.Model.GetEntityTypes()
            .Select(t => t.ClrType)
            .Where(t => typeof(IAggregateRoot).IsAssignableFrom(t))
            .OrderBy(t => t.Name, StringComparer.Ordinal)];
        return known.Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is { } type
            ? type
            : new UnknownAggregateType(name, known.ConvertAll(t => t.Name));
    }

    /// <summary>
    /// <see cref="Find"/>, for a query that reaches every type: its own permission says nothing about the type, so the
    /// caller also needs the type's <see cref="ReadPermissionAttribute"/>. A type without one is for administrators only.
    /// </summary>
    public static OneOf<Type, UnknownAggregateType, AuthForbidden> FindReadable(ActionContext ctx, string name)
    {
        if (Find(ctx.Db, name).TryPickT1(out var unknown, out var type))
        {
            return unknown;
        }

        // Checked on the type that was found, so the casing of the name cannot get around it. The system reads everything.
        var permission = type.GetCustomAttribute<ReadPermissionAttribute>()?.Permission;
        return ctx.User is { } user && !user.Can(permission) ? AuthForbidden.For(permission, user) : type;
    }
}
