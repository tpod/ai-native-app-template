using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Buildings;
using FluentValidation;

namespace AppTemplate.Api.Features.Buildings;

public sealed class CreateBuildingInputValidator : AbstractValidator<CreateBuildingInput>
{
    public CreateBuildingInputValidator()
    {
        RuleFor(x => x.Name).MustBeValid(BuildingName.Create);
        RuleFor(x => x.Address).MustBeValid(BuildingAddress.Create);
    }
}

public sealed class RenameBuildingInputValidator : AbstractValidator<RenameBuildingInput>
{
    public RenameBuildingInputValidator()
    {
        RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion(BuildingIdSuggestion.Text);
        RuleFor(x => x.Name).MustBeValid(BuildingName.Create);
    }
}

public sealed class ArchiveBuildingInputValidator : AbstractValidator<ArchiveBuildingInput>
{
    public ArchiveBuildingInputValidator() => RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion(BuildingIdSuggestion.Text);
}

public sealed class AddBuildingOfficerInputValidator : AbstractValidator<AddBuildingOfficerInput>
{
    public AddBuildingOfficerInputValidator()
    {
        RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion(BuildingIdSuggestion.Text);
        RuleFor(x => x.UserId).NotEmpty().WithSuggestion("Use an id returned by list_users with role [\"officer\"].");
    }
}

public sealed class RemoveBuildingOfficerInputValidator : AbstractValidator<RemoveBuildingOfficerInput>
{
    public RemoveBuildingOfficerInputValidator()
    {
        RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion(BuildingIdSuggestion.Text);
        RuleFor(x => x.UserId).NotEmpty().WithSuggestion("Use the id of an officer returned by get_building.");
    }
}

public sealed class ListBuildingsInputValidator : ListInputValidator<ListBuildingsInput, BuildingSort>
{
    public ListBuildingsInputValidator() => Filter(x => x.Status);
}

public sealed class GetBuildingInputValidator : AbstractValidator<GetBuildingInput>
{
    public GetBuildingInputValidator() => RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion(BuildingIdSuggestion.Text);
}

internal static class BuildingIdSuggestion
{
    public const string Text = "Use an id returned by list_buildings.";
}

public sealed class GetBuildingsInputValidator : AbstractValidator<GetBuildingsInput>
{
    private const int Most = 100;

    public GetBuildingsInputValidator()
    {
        RuleFor(x => x.BuildingIds).Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode("building_ids.empty").WithSuggestion("Pass at least one id from list_buildings.")
            .Must(ids => ids.Count <= Most).WithErrorCode("building_ids.too_many").WithMessage($"More than {Most} ids.")
            .WithSuggestion($"Ask for at most {Most} buildings at a time.");
    }
}
