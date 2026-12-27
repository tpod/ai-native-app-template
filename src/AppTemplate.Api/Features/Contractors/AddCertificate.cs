using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Contractors;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record AddCertificateInput(Guid ContractorId, CertificateKind Kind, string Reference, DateOnly ValidUntil);

[Action("add_certificate", "Record a certificate of a contractor: gas_registration or liability_insurance, with its number and its last valid day. A renewed certificate is a new one; keep the old one. Warns contractor.certificate_expired when the last valid day has passed.", Permission = "contractors.manage")]
public sealed class AddCertificate(IOptions<SettingsOptions> options) : IMutation<AddCertificateInput, Contractor>
{
    public async Task<OneOf<Contractor, ContractorNotFound>> Load(AddCertificateInput input, ActionContext ctx)
        => await ContractorLookup.Find(input.ContractorId, ctx) is { } contractor ? contractor : new ContractorNotFound(ContractorId.From(input.ContractorId));

    public Task<OneOf<Success, ValidationFailed>> Apply(Contractor target, AddCertificateInput input, ActionContext ctx)
    {
        if (CertificateReference.Create(input.Reference).TryPickT1(out var badReference, out var reference))
        {
            return Task.FromResult<OneOf<Success, ValidationFailed>>(ValidationFailed.For("reference", badReference));
        }

        if (input.ValidUntil < CalendarDays.Today(ctx.Time.GetUtcNow(), options.Value.Zone))
        {
            ctx.Warn("contractor.certificate_expired", "The last valid day has passed, so this certificate no longer allows any work.");
        }

        target.AddCertificate(CertificateId.From(ctx.NewId()), input.Kind, reference, input.ValidUntil);
        return Task.FromResult<OneOf<Success, ValidationFailed>>(new Success());
    }

    public string Summarize(Contractor target, AddCertificateInput input)
        => $"Add {CertificateWords.Of(input.Kind)} '{input.Reference.Trim()}' to '{target.Name.Value}', valid until {input.ValidUntil.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}

internal static class CertificateWords
{
    public static string Of(CertificateKind kind) => kind switch
    {
        CertificateKind.GasRegistration => "gas registration",
        CertificateKind.LiabilityInsurance => "liability insurance",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };
}
