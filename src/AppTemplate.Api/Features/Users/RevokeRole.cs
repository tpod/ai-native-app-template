using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Users;

public sealed record RevokeRoleInput(Guid UserId, Role Role);

[Action("revoke_role", "Take one role away from a user; it takes effect on their next call. The app's only admin cannot lose the admin role. Warns user.unchanged when the user does not have the role.", Destructive = true, Permission = "users.manage")]
public sealed class RevokeRole : IMutation<RevokeRoleInput, User>, IGuardedByRules
{
    // Every rule is about the admin role, so only the input tells whether one applies.
    public static IReadOnlyList<BusinessRule> Rules => [UserRules.TwoAdmins, UserRules.OwnAdminRole, UserRules.AdminByAdmin];

    public async Task<OneOf<User, UserNotFound>> Load(RevokeRoleInput input, ActionContext ctx)
        => await UserLookup.Find(input.UserId, ctx) is { } user ? user : new UserNotFound(UserId.From(input.UserId));

    public async Task<OneOf<Success, UserLastAdmin, RuleBlocked>> Apply(User target, RevokeRoleInput input, ActionContext ctx)
    {
        if (!target.HasRole(input.Role))
        {
            ctx.Warn("user.unchanged", "The user does not have this role; nothing will change.");
        }

        // Only revoking the admin role needs others who hold it.
        var otherAdmins = input.Role == Role.Admin ? await UserLookup.CountAdminsWhoStay(target.Id, ctx) : 0;
        return target.RevokeRole(input.Role, otherAdmins, UserLookup.ChangerOf(ctx), ctx.Time.GetUtcNow());
    }

    public string Summarize(User target, RevokeRoleInput input)
        => $"Revoke the {input.Role.ToString().ToLowerInvariant()} role from '{target.Name.Value}'.";

    public object ToResult(User target) => UserDto.From(target);
}
