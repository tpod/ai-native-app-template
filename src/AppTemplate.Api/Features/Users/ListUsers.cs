using AppTemplate.Api.Actions;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Users;

public sealed record ListUsersInput;

[Query("list_users", "List every user with their roles, ordered by name.", Permission = "users.read")]
public sealed class ListUsers : IQuery<ListUsersInput, IReadOnlyList<UserDto>>
{
    public async Task<OneOf<IReadOnlyList<UserDto>>> Run(ListUsersInput input, ActionContext ctx)
    {
        // Names are not unique, so the id keeps the order stable.
        var users = await ctx.Db.Users.AsNoTracking()
            .Include(u => u.Roles)
            .OrderBy(u => u.Name).ThenBy(u => u.Id)
            .ToListAsync(ctx.CancellationToken);
        return users.ConvertAll(UserDto.From);
    }
}
