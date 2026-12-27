using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Homes;
using FluentValidation;

namespace AppTemplate.Api.Features.Homes;

public sealed class AddHomeInputValidator : AbstractValidator<AddHomeInput>
{
    public AddHomeInputValidator()
    {
        RuleFor(x => x.BuildingId).NotEmpty().WithSuggestion("Use an id returned by list_buildings.");
        RuleFor(x => x.Label).MustBeValid(HomeLabel.Create);
    }
}

public sealed class MoveInTenantInputValidator : AbstractValidator<MoveInTenantInput>
{
    public MoveInTenantInputValidator()
    {
        RuleFor(x => x.HomeId).NotEmpty().WithSuggestion(HomeIdSuggestion.Text);
        RuleFor(x => x.TenantId).NotEmpty().WithSuggestion("Use an id returned by list_people.");
    }
}

public sealed class MoveOutTenantInputValidator : AbstractValidator<MoveOutTenantInput>
{
    public MoveOutTenantInputValidator()
    {
        RuleFor(x => x.HomeId).NotEmpty().WithSuggestion(HomeIdSuggestion.Text);
        RuleFor(x => x.TenantId).NotEmpty().WithSuggestion("Use the tenantId of a tenancy returned by get_home.");
    }
}

public sealed class ListHomesInputValidator : ListInputValidator<ListHomesInput, HomeSort>;

public sealed class ListPeopleInputValidator : ListInputValidator<ListPeopleInput, PersonSort>;

public sealed class GetHomeInputValidator : AbstractValidator<GetHomeInput>
{
    public GetHomeInputValidator() => RuleFor(x => x.HomeId).NotEmpty().WithSuggestion(HomeIdSuggestion.Text);
}

internal static class HomeIdSuggestion
{
    public const string Text = "Use an id returned by list_homes.";
}
