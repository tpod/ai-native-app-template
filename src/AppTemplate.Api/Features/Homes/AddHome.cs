using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Homes;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Homes;

public sealed record AddHomeInput(Guid BuildingId, string Label);

[Action("add_home", "Add an empty home to an active building that the caller is an officer of. Labels, such as 'Flat 12', are unique in their building, ignoring case. Move people in with move_in_tenant.", Permission = "homes.manage")]
public sealed class AddHome : IMutation<AddHomeInput, Home>
{
    // Each call has a handler of its own, so Load can keep what the summary needs.
    private Building? _building;

    public async Task<OneOf<Home, BuildingNotFound, AuthRecordForbidden, BuildingIsArchived, HomeLabelTaken, ValidationFailed>> Load(
        AddHomeInput input, ActionContext ctx)
    {
        if (HomeLabel.Create(input.Label).TryPickT1(out var badLabel, out var label))
        {
            return ValidationFailed.For("label", badLabel);
        }

        _building = await BuildingLookup.Find(input.BuildingId, ctx);
        if (_building is null)
        {
            return new BuildingNotFound(BuildingId.From(input.BuildingId));
        }

        if (!BuildingLookup.IsOfficerOf(_building.Id, ctx))
        {
            return new AuthRecordForbidden(nameof(Building), input.BuildingId.ToString());
        }

        // Archived at the same moment, the building must not get another home.
        ctx.DependOn(_building);
        var holder = await HomeLookup.FindLabelHolder(_building.Id, label, ctx);
        return Home.Add(HomeId.From(ctx.NewId()), _building, label, holder)
            .Match<OneOf<Home, BuildingNotFound, AuthRecordForbidden, BuildingIsArchived, HomeLabelTaken, ValidationFailed>>(
                home =>
                {
                    ctx.Db.Homes.Add(home);
                    return home;
                },
                archived => archived,
                taken => taken);
    }

    public Task<OneOf<Success>> Apply(Home target, AddHomeInput input, ActionContext ctx) => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(Home target, AddHomeInput input) => $"Add '{target.Label.Value}' to '{_building!.Name.Value}'.";

    public object ToResult(Home target) => HomeDto.From(target);
}
