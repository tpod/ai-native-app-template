using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Users;

public enum UserSort
{
    Name,
}

/// <summary>
/// Every <see cref="Domain.Users.Role"/>, and <see cref="None"/> for users who hold no role. The definition below does
/// not build while a role is missing here.
/// </summary>
public enum UserRoleFilter
{
    Admin,
    Member,
    Viewer,
    Officer, // example:line
    Tenant, // example:line
    Contractor, // example:line
    None,
}

public sealed record ListUsersInput(
    IReadOnlyList<UserRoleFilter>? Role = null,
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    UserSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<UserSort>;

[Query(
    "list_users",
    "List users with their roles, ordered by name. Search matches part of the name; role keeps users who hold at least one of the given roles, and none stands for users without any role.",
    Permission = "users.read")]
public sealed class ListUsers : IQuery<ListUsersInput, Page<UserDto>>
{
    private static readonly ListDefinition<User, ListUsersInput, UserSort> List =
        ListDefinition.For<User, ListUsersInput, UserSort>(u => u.Id)
            .Search(u => u.Name)
            .FilterAny(i => i.Role, u => u.Roles.Select(r => r.Role), none: UserRoleFilter.None)
            .Sort(UserSort.Name, u => u.Name)
            .Build();

    public async Task<OneOf<Page<UserDto>>> Run(ListUsersInput input, ActionContext ctx)
    {
        var page = await List.ToPage(
            ctx.Db.Users.AsNoTracking(),
            input,
            u => new UserDto(u.Id.Value, u.Name.Value, u.Roles.Select(r => r.Role).ToList()),
            ctx.CancellationToken);

        // In the order of the enum. The database stores the names as text, so it would order them by letter.
        return page with { Items = [.. page.Items.Select(u => u with { Roles = [.. u.Roles.Order()] })] };
    }
}
