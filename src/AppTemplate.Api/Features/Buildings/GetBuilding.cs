using AppTemplate.Api.Actions;
using AppTemplate.Domain.Buildings;
using OneOf;

namespace AppTemplate.Api.Features.Buildings;

public sealed record GetBuildingInput(Guid BuildingId);

[Query("get_building", "Get one building with its officers and its number of homes. The homes are in list_homes.", Permission = "buildings.read")]
public sealed class GetBuilding : IQuery<GetBuildingInput, BuildingDetailDto>
{
    public async Task<OneOf<BuildingDetailDto, BuildingNotFound>> Run(GetBuildingInput input, ActionContext ctx)
    {
        var id = BuildingId.From(input.BuildingId);
        return (await BuildingDetails.Read([id], ctx)) is [var building] ? building : new BuildingNotFound(id);
    }
}
