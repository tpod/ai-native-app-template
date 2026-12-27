using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Buildings;

public sealed record RenameBuildingInput(Guid BuildingId, string Name);

[Action("rename_building", "Rename an active building. Names are unique among active buildings, ignoring case. Warns building.unchanged when the name is the same.", Permission = "buildings.manage")]
public sealed class RenameBuilding : IMutation<RenameBuildingInput, Building>
{
    public async Task<OneOf<Building, BuildingNotFound>> Load(RenameBuildingInput input, ActionContext ctx)
        => await BuildingLookup.Find(input.BuildingId, ctx) is { } building ? building : new BuildingNotFound(BuildingId.From(input.BuildingId));

    public async Task<OneOf<Success, ValidationFailed, BuildingIsArchived, BuildingNameTaken>> Apply(
        Building target, RenameBuildingInput input, ActionContext ctx)
    {
        if (BuildingName.Create(input.Name).TryPickT1(out var error, out var name))
        {
            return ValidationFailed.For("name", error);
        }

        if (name == target.Name)
        {
            ctx.Warn("building.unchanged", "The new name is the same as the current name; nothing will change.");
        }

        var holder = await BuildingLookup.FindNameHolder(name, ctx);
        return target.Rename(name, holder).Match<OneOf<Success, ValidationFailed, BuildingIsArchived, BuildingNameTaken>>(
            success => success, archived => archived, taken => taken);
    }

    public string Summarize(Building target, RenameBuildingInput input) => $"Rename building '{target.Name.Value}' to '{input.Name.Trim()}'.";

    public object ToResult(Building target) => BuildingDto.From(target);
}
