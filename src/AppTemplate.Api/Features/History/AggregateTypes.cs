using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <summary>Resolves the aggregate type names that callers pass to the generic queries.</summary>
internal static class AggregateTypes
{
    /// <summary>The aggregate root in the model with this type name, ignoring case.</summary>
    public static OneOf<Type, UnknownAggregateType> Find(AppDbContext db, string name)
    {
        var known = All(db);
        return known.Find(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) is { } type
            ? type
            : new UnknownAggregateType(name, known.ConvertAll(t => t.Name));
    }

    /// <summary>Every aggregate root whose <see cref="ReadPermissionAttribute"/> the caller has. The system reads everything.</summary>
    public static List<Type> AllReadable(ActionContext ctx)
        => All(ctx.Db).FindAll(type => ctx.User is not { } user || user.Can(AggregateReadPermissions.Of(type)));

    private static List<Type> All(AppDbContext db)
        => [.. db.Model.GetEntityTypes()
            .Select(t => t.ClrType)
            .Where(t => typeof(IAggregateRoot).IsAssignableFrom(t))
            .OrderBy(t => t.Name, StringComparer.Ordinal)];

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
        var permission = AggregateReadPermissions.Of(type);
        return ctx.User is { } user && !user.Can(permission) ? AuthForbidden.For(permission, user) : type;
    }

    /// <summary>
    /// After <see cref="FindReadable"/>: refuses a record that is in none of the caller's access groups. The groups come
    /// from the record's newest history row, so it also works for a deleted record. A grouped record without any row does
    /// not exist, and one whose newest row holds no groups at all (null) dates from before the type had groups: only a
    /// caller who sees every group may read it.
    /// </summary>
    /// <param name="id">As history stores it: a lowercase GUID for Guid ids.</param>
    public static async Task<AuthRecordForbidden?> FindForbidden(ActionContext ctx, Type type, string id)
    {
        if (ctx.Access.Groups is null || !typeof(IAccessGrouped).IsAssignableFrom(type))
        {
            return null;
        }

        var newest = await ctx.Db.History.AsNoTracking()
            .Where(h => h.AggregateType == type.Name && h.AggregateId == id)
            .OrderByDescending(h => h.Id)
            .Select(h => new { h.AccessGroups })
            .FirstOrDefaultAsync(ctx.CancellationToken);
        return newest is null || (newest.AccessGroups is { } groups && ctx.Access.CanSeeGroups(groups))
            ? null
            : new AuthRecordForbidden(type.Name, id);
    }
}
