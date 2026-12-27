using AppTemplate.Api.Actions;
using AppTemplate.Api.Features.Users;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Buildings;

public sealed record AddBuildingOfficerInput(Guid BuildingId, Guid UserId);

[Action("add_building_officer", "Make a user with the officer role responsible for an active building. They then see and manage its homes, including everything that happened before. Warns building.unchanged when they are already.", Permission = "buildings.manage")]
public sealed class AddBuildingOfficer : IMutation<AddBuildingOfficerInput, Building>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private User? _user;

    public async Task<OneOf<Building, BuildingNotFound, UserNotFound>> Load(AddBuildingOfficerInput input, ActionContext ctx)
    {
        if (await BuildingLookup.Find(input.BuildingId, ctx) is not { } building)
        {
            return new BuildingNotFound(BuildingId.From(input.BuildingId));
        }

        _user = await UserLookup.Find(input.UserId, ctx);
        if (_user is null)
        {
            return new UserNotFound(UserId.From(input.UserId));
        }

        ctx.DependOn(_user); // their role decides
        return building;
    }

    public Task<OneOf<Success, BuildingIsArchived, UserRoleMissing>> Apply(Building target, AddBuildingOfficerInput input, ActionContext ctx)
    {
        if (target.HasOfficer(_user!.Id))
        {
            ctx.Warn("building.unchanged", "The user is already an officer of this building; nothing will change.");
        }

        return Task.FromResult(target.AddOfficer(_user));
    }

    public string Summarize(Building target, AddBuildingOfficerInput input) => $"Make '{_user!.Name.Value}' an officer of '{target.Name.Value}'.";

    public object ToResult(Building target) => BuildingDto.From(target);
}
