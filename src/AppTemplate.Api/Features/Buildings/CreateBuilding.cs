using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Buildings;

public sealed record CreateBuildingInput(string Name, string Address);

[Action("create_building", "Create a building without homes or officers. Names are unique among active buildings, ignoring case. Give it officers with add_building_officer: only they may add homes and see them.", Permission = "buildings.manage")]
public sealed class CreateBuilding : IMutation<CreateBuildingInput, Building>
{
    public async Task<OneOf<Building, BuildingNameTaken, ValidationFailed>> Load(CreateBuildingInput input, ActionContext ctx)
    {
        if (BuildingName.Create(input.Name).TryPickT1(out var badName, out var name))
        {
            return ValidationFailed.For("name", badName);
        }

        if (BuildingAddress.Create(input.Address).TryPickT1(out var badAddress, out var address))
        {
            return ValidationFailed.For("address", badAddress);
        }

        var holder = await BuildingLookup.FindNameHolder(name, ctx);
        if (Building.Create(BuildingId.From(ctx.NewId()), name, address, holder).TryPickT1(out var taken, out var building))
        {
            return taken;
        }

        ctx.Db.Buildings.Add(building);
        return building;
    }

    public Task<OneOf<Success>> Apply(Building target, CreateBuildingInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(Building target, CreateBuildingInput input) => $"Create building '{target.Name.Value}'.";

    public object ToResult(Building target) => BuildingDto.From(target);
}
