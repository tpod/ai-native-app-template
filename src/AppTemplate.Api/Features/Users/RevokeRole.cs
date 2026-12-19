using AppTemplate.Api.Actions;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Users;

public sealed record RevokeRoleInput(Guid UserId, Role Role);

[Action("revoke_role", "Take one role away from a user; it takes effect on their next call. The app's only admin cannot lose the admin role. Warns user.unchanged when the user does not have the role.", Destructive = true, Permission = "users.manage")]
public sealed class RevokeRole : IMutation<RevokeRoleInput, User>
{
    public async Task<OneOf<User, UserNotFound>> Load(RevokeRoleInput input, ActionContext ctx)
        => await UserLookup.Find(input.UserId, ctx) is { } user ? user : new UserNotFound(UserId.From(input.UserId));

    public async Task<OneOf<Success, UserLastAdmin>> Apply(User target, RevokeRoleInput input, ActionContext ctx)
    {
        if (!target.HasRole(input.Role))
        {
            ctx.Warn("user.unchanged", "The user does not have this role; nothing will change.");
        }

        // Only the admin role needs someone else who holds it.
        return target.RevokeRole(input.Role, input.Role != Role.Admin || await UserLookup.AnotherAdminStays(target.Id, ctx));
    }

    public string Summarize(User target, RevokeRoleInput input)
        => $"Revoke the {input.Role.ToString().ToLowerInvariant()} role from '{target.Name.Value}'.";

    public object ToResult(User target) => UserDto.From(target);
}
