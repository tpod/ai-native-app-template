using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Api.Features.Users;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Homes;

public sealed record MoveOutTenantInput(Guid HomeId, Guid TenantId, DateOnly To);

[Action("move_out_tenant", "Record that a tenant has moved out of a home. 'to' is their last day, and not in the future. They can no longer see the home; repairs they reported stay theirs.", Destructive = true, Permission = "homes.manage")]
public sealed class MoveOutTenant(IOptions<SettingsOptions> options) : IMutation<MoveOutTenantInput, Home>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private User? _tenant;

    public async Task<OneOf<Home, HomeNotFound, AuthRecordForbidden, UserNotFound>> Load(MoveOutTenantInput input, ActionContext ctx)
    {
        if (await HomeLookup.Find(input.HomeId, ctx) is not { } home)
        {
            return new HomeNotFound(HomeId.From(input.HomeId));
        }

        // An officer may live in a building that is not theirs. They see that home, and do not manage it.
        if (!BuildingLookup.IsOfficerOf(home.BuildingId, ctx))
        {
            return new AuthRecordForbidden(nameof(Home), input.HomeId.ToString());
        }

        _tenant = await UserLookup.Find(input.TenantId, ctx);
        return _tenant is null ? new UserNotFound(UserId.From(input.TenantId)) : home;
    }

    public Task<OneOf<Success, HomeNotATenant, HomeDateInFuture, HomeEndsBeforeStart>> Apply(Home target, MoveOutTenantInput input, ActionContext ctx)
        => Task.FromResult(target.MoveOut(_tenant!.Id, input.To, HomeLookup.Today(ctx, options.Value)));

    public string Summarize(Home target, MoveOutTenantInput input) => $"Move '{_tenant!.Name.Value}' out of '{target.Label.Value}'.";

    public object ToResult(Home target) => HomeDto.From(target);
}
