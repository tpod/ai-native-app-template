using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class AddCertificateTests : HousingTestBase
{
    [Fact]
    [Covers("add_certificate", Case.HappyPath)]
    public async Task PreviewAndExecute_ValidCertificate_IsListed()
    {
        var contractorId = await CreateContractor();

        var (p, e) = await PreviewAndExecute(
            "add_certificate", new { contractorId, kind = "gas_registration", reference = " 512345 ", validUntil = Today });

        p.Body.GetProperty("summary").GetString().ShouldBe("Add gas registration '512345' to 'Dampco Ltd', valid until 2026-01-01.");
        p.Body.GetProperty("warnings").GetArrayLength().ShouldBe(0);
        e.ShouldSucceed();
        var certificate = (await Query("get_contractor", new { contractorId })).Body.GetProperty("certificates").EnumerateArray().ShouldHaveSingleItem();
        certificate.GetProperty("kind").GetString().ShouldBe("gas_registration");
        certificate.GetProperty("reference").GetString().ShouldBe("512345");
        certificate.GetProperty("validUntil").GetString().ShouldBe(Today);
    }

    [Fact]
    public async Task PreviewAndExecute_Expired_WarnsAndIsRecorded()
    {
        var contractorId = await CreateContractor();

        var (p, e) = await PreviewAndExecute(
            "add_certificate", new { contractorId, kind = "liability_insurance", reference = "LI-1", validUntil = "2025-12-31" });

        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("contractor.certificate_expired");
        e.ShouldSucceed();
    }

    [Fact]
    [Covers("add_certificate", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("add_certificate", new { contractorId = Guid.NewGuid(), kind = "gas_registration", reference = "1", validUntil = Today }))
            .ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("add_certificate", "validation.failed")]
    public async Task Preview_BadInput_ReturnsFieldErrors()
    {
        var p = await Preview("add_certificate", new { contractorId = Guid.NewGuid(), kind = 9, reference = " ", validUntil = default(DateOnly) });

        p.ShouldHaveFieldError("kind", "kind.enum");
        p.ShouldHaveFieldError("reference", "certificate_reference.empty");
        p.ShouldHaveFieldError("validUntil", "valid_until.not_empty");
    }

    [Fact]
    [Covers("add_certificate", Case.Stale)]
    public async Task Execute_ContractorChangedSincePreview_ReturnsStale()
    {
        var input = new { contractorId = await CreateContractor(), kind = "gas_registration", reference = "1", validUntil = Today };
        var p = await Preview("add_certificate", input);
        await Do("suspend_contractor", new { input.contractorId });

        var e = await Execute("add_certificate", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }
}
