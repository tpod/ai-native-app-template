using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Users;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Buildings;

public sealed record RemoveBuildingOfficerInput(Guid BuildingId, Guid UserId);

[Action("remove_building_officer", "Stop a user being an officer of a building. They lose access to its homes at once; their role stays. Warns building.unchanged when they are not one.", Destructive = true, Permission = "buildings.manage")]
public sealed class RemoveBuildingOfficer : IMutation<RemoveBuildingOfficerInput, Building>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private User? _user;

    public async Task<OneOf<Building, BuildingNotFound, UserNotFound>> Load(RemoveBuildingOfficerInput input, ActionContext ctx)
    {
        if (await BuildingLookup.Find(input.BuildingId, ctx) is not { } building)
        {
            return new BuildingNotFound(BuildingId.From(input.BuildingId));
        }

        _user = await UserLookup.Find(input.UserId, ctx);
        return _user is null ? new UserNotFound(UserId.From(input.UserId)) : building;
    }

    public Task<OneOf<Success>> Apply(Building target, RemoveBuildingOfficerInput input, ActionContext ctx)
    {
        if (!target.HasOfficer(_user!.Id))
        {
            ctx.Warn("building.unchanged", "The user is not an officer of this building; nothing will change.");
        }

        return Task.FromResult(target.RemoveOfficer(_user.Id));
    }

    public string Summarize(Building target, RemoveBuildingOfficerInput input)
        => $"Remove '{_user!.Name.Value}' as an officer of '{target.Name.Value}'.";

    public object ToResult(Building target) => BuildingDto.From(target);
}
