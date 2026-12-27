using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Api.Features.Users;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Homes;

public sealed record MoveInTenantInput(Guid HomeId, Guid TenantId, DateOnly From);

[Action("move_in_tenant", "Record that a person with the tenant role has moved into a home, on a day that is not in the future. Several people can live in one home. They can then see the home and report repairs for it.", Permission = "homes.manage")]
public sealed class MoveInTenant(IOptions<SettingsOptions> options) : IMutation<MoveInTenantInput, Home>
{
    // Each call has a handler of its own, so Load can keep what Apply and the summary need.
    private User? _tenant;
    private Building? _building;

    public async Task<OneOf<Home, HomeNotFound, AuthRecordForbidden, UserNotFound>> Load(MoveInTenantInput input, ActionContext ctx)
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

        // Archived at the same moment, the building must not get another tenant.
        _building = await BuildingLookup.Find(home.BuildingId, ctx) ?? throw new InvalidOperationException($"Home {input.HomeId} has no building.");
        ctx.DependOn(_building);
        _tenant = await UserLookup.Find(input.TenantId, ctx);
        if (_tenant is null)
        {
            return new UserNotFound(UserId.From(input.TenantId));
        }

        ctx.DependOn(_tenant); // their role decides
        return home;
    }

    public Task<OneOf<Success, BuildingIsArchived, UserRoleMissing, HomeAlreadyTenant, HomeDateInFuture>> Apply(
        Home target, MoveInTenantInput input, ActionContext ctx)
        => Task.FromResult(target.MoveIn(TenancyId.From(ctx.NewId()), _tenant!, input.From, _building!, HomeLookup.Today(ctx, options.Value)));

    public string Summarize(Home target, MoveInTenantInput input)
        => $"Move '{_tenant!.Name.Value}' into '{target.Label.Value}', '{_building!.Name.Value}'.";

    public object ToResult(Home target) => HomeDto.From(target);
}
