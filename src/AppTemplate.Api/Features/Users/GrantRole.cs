using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Users;

public sealed record GrantRoleInput(Guid UserId, Role Role);

[Action("grant_role", "Give a user one more role. A user may do whatever any of their roles allows; admin may do everything. Warns user.unchanged when the user already has the role.", Permission = "users.manage")]
public sealed class GrantRole : IMutation<GrantRoleInput, User>, ICheckRulesNow<User>
{
    public static IReadOnlyList<BusinessRule> Rules => [UserRules.NoSelfGrant, UserRules.AdminByAdmin];

    public async Task<RuleCheck?> CheckNow(Guid subjectId, ActionContext ctx)
        => (await UserLookup.Find(subjectId, ctx))?.CheckGrantRole(role: null, UserLookup.ChangerOf(ctx), ctx.Time.GetUtcNow());

    public async Task<OneOf<User, UserNotFound>> Load(GrantRoleInput input, ActionContext ctx)
        => await UserLookup.Find(input.UserId, ctx) is { } user ? user : new UserNotFound(UserId.From(input.UserId));

    public Task<OneOf<Success, RuleBlocked>> Apply(User target, GrantRoleInput input, ActionContext ctx)
    {
        if (target.HasRole(input.Role))
        {
            ctx.Warn("user.unchanged", "The user already has this role; nothing will change.");
        }

        return Task.FromResult(target.GrantRole(input.Role, UserLookup.ChangerOf(ctx), ctx.Time.GetUtcNow()));
    }

    public string Summarize(User target, GrantRoleInput input)
        => $"Grant the {input.Role.ToString().ToLowerInvariant()} role to '{target.Name.Value}'.";

    public object ToResult(User target) => UserDto.From(target);
}
