using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Contractors;
using FluentValidation;

namespace AppTemplate.Api.Features.Contractors;

public sealed class CreateContractorInputValidator : AbstractValidator<CreateContractorInput>
{
    public CreateContractorInputValidator() => RuleFor(x => x.Name).MustBeValid(ContractorName.Create);
}

public sealed class AddCertificateInputValidator : AbstractValidator<AddCertificateInput>
{
    public AddCertificateInputValidator()
    {
        RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
        RuleFor(x => x.Kind).IsInEnum().WithSuggestion("Use one of: \"gas_registration\", \"liability_insurance\".");
        RuleFor(x => x.Reference).MustBeValid(CertificateReference.Create);
        RuleFor(x => x.ValidUntil).NotEmpty().WithSuggestion("Give the last valid day on the certificate, such as \"2027-03-31\".");
    }
}

public sealed class RemoveCertificateInputValidator : AbstractValidator<RemoveCertificateInput>
{
    public RemoveCertificateInputValidator()
    {
        RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
        RuleFor(x => x.CertificateId).NotEmpty().WithSuggestion("Use the id of a certificate returned by get_contractor.");
    }
}

public sealed class SuspendContractorInputValidator : AbstractValidator<SuspendContractorInput>
{
    public SuspendContractorInputValidator() => RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
}

public sealed class ReinstateContractorInputValidator : AbstractValidator<ReinstateContractorInput>
{
    public ReinstateContractorInputValidator() => RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
}

public sealed class AddContractorUserInputValidator : AbstractValidator<AddContractorUserInput>
{
    public AddContractorUserInputValidator()
    {
        RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
        RuleFor(x => x.UserId).NotEmpty().WithSuggestion("Use an id returned by list_users with role [\"contractor\"].");
    }
}

public sealed class RemoveContractorUserInputValidator : AbstractValidator<RemoveContractorUserInput>
{
    public RemoveContractorUserInputValidator()
    {
        RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
        RuleFor(x => x.UserId).NotEmpty().WithSuggestion("Use the id of a user returned by get_contractor.");
    }
}

public sealed class ListContractorsInputValidator : ListInputValidator<ListContractorsInput, ContractorSort>
{
    public ListContractorsInputValidator() => Filter(x => x.Status);
}

public sealed class GetContractorInputValidator : AbstractValidator<GetContractorInput>
{
    public GetContractorInputValidator() => RuleFor(x => x.ContractorId).NotEmpty().WithSuggestion(ContractorSuggestions.Id);
}

internal static class ContractorSuggestions
{
    public const string Id = "Use an id returned by list_contractors.";
}
