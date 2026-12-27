using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Contractors;

[Error("contractor.not_found", ErrorKind.NotFound, "Contractor not found")]
public sealed record ContractorNotFound(ContractorId ContractorId) : AppError
{
    public override string Message => $"Contractor {ContractorId.Value} does not exist.";
    public override string Suggestion => "Search list_contractors for the contractor's name to find its id.";
    public override object? Details => new { contractorId = ContractorId.Value };
}

[Error("contractor.name_taken", ErrorKind.Conflict, "Contractor name already taken")]
public sealed record ContractorNameTaken(string Name, ContractorId ExistingContractorId) : AppError
{
    public override string Message => $"A contractor named '{Name}' already exists.";
    public override string Suggestion => "Use the existing contractor, or choose a name that tells the two firms apart; reinstate_contractor brings back a suspended one.";
    public override object? Details => new { name = Name, existingContractorId = ExistingContractorId.Value };
}

[Error("contractor.certificate_not_found", ErrorKind.NotFound, "Certificate not found")]
public sealed record ContractorCertificateNotFound(ContractorId ContractorId, CertificateId CertificateId) : AppError
{
    public override string Message => $"Contractor {ContractorId.Value} has no certificate {CertificateId.Value}.";
    public override string Suggestion => "Call get_contractor to see its certificates and their ids.";
    public override object? Details => new { contractorId = ContractorId.Value, certificateId = CertificateId.Value };
}
