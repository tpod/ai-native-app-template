using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class RemoveCertificateTests : HousingTestBase
{
    [Fact]
    [Covers("remove_certificate", Case.HappyPath)]
    public async Task PreviewAndExecute_OneOfTwo_LeavesTheOther()
    {
        var contractorId = await CreateContractor();
        var kept = await AddCertificate(contractorId, "liability_insurance");
        var certificateId = await AddCertificate(contractorId);

        var (p, e) = await PreviewAndExecute("remove_certificate", new { contractorId, certificateId });

        p.Body.GetProperty("summary").GetString()!.ShouldStartWith("Remove gas registration '");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("certificates").EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(kept);
    }

    [Fact]
    [Covers("remove_certificate", "contractor.certificate_not_found")]
    public async Task Preview_UnknownCertificate_ReturnsNotFound()
        => (await Preview("remove_certificate", new { contractorId = await CreateContractor(), certificateId = Guid.NewGuid() }))
            .ShouldFailWith("contractor.certificate_not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("remove_certificate", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("remove_certificate", new { contractorId = Guid.NewGuid(), certificateId = Guid.NewGuid() }))
            .ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("remove_certificate", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("remove_certificate", new { contractorId = Guid.NewGuid(), certificateId = Guid.Empty }))
            .ShouldHaveFieldError("certificateId", "certificate_id.not_empty");

    [Fact]
    [Covers("remove_certificate", Case.Stale)]
    public async Task Execute_RemovedSincePreview_ReturnsStale()
    {
        var contractorId = await CreateContractor();
        var input = new { contractorId, certificateId = await AddCertificate(contractorId) };
        var p = await Preview("remove_certificate", input);
        await Do("remove_certificate", input);

        (await Execute("remove_certificate", input, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
