using AppTemplate.Api.Actions;
using AppTemplate.Domain.Contractors;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Contractors;

public sealed record RemoveCertificateInput(Guid ContractorId, Guid CertificateId);

[Action("remove_certificate", "Remove a certificate that was recorded by mistake or withdrawn by the body that issued it. An expired one can stay: it allows nothing.", Destructive = true, Permission = "contractors.manage")]
public sealed class RemoveCertificate : IMutation<RemoveCertificateInput, Contractor>
{
    public async Task<OneOf<Contractor, ContractorNotFound>> Load(RemoveCertificateInput input, ActionContext ctx)
        => await ContractorLookup.Find(input.ContractorId, ctx) is { } contractor ? contractor : new ContractorNotFound(ContractorId.From(input.ContractorId));

    public Task<OneOf<Success, ContractorCertificateNotFound>> Apply(Contractor target, RemoveCertificateInput input, ActionContext ctx)
        => Task.FromResult(target.RemoveCertificate(CertificateId.From(input.CertificateId)));

    public string Summarize(Contractor target, RemoveCertificateInput input)
        => target.Certificates.FirstOrDefault(c => c.Id.Value == input.CertificateId) is { } certificate
            ? $"Remove {CertificateWords.Of(certificate.Kind)} '{certificate.Reference.Value}' from '{target.Name.Value}'."
            : $"Remove a certificate from '{target.Name.Value}'.";

    public object ToResult(Contractor target) => ContractorDto.From(target);
}
