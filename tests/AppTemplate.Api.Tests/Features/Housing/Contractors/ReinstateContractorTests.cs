using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class ReinstateContractorTests : HousingTestBase
{
    [Fact]
    [Covers("reinstate_contractor", Case.HappyPath)]
    public async Task PreviewAndExecute_Suspended_IsActiveAgain()
    {
        var (p, e) = await PreviewAndExecute("reinstate_contractor", new { contractorId = await CreateSuspended() });

        p.Body.GetProperty("summary").GetString().ShouldBe("Reinstate contractor 'Dampco Ltd'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("active");
    }

    [Fact]
    public async Task Preview_NotSuspended_WarnsAndChangesNothing()
    {
        var p = await Preview("reinstate_contractor", new { contractorId = await CreateContractor() });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("contractor.unchanged");
    }

    [Fact]
    [Covers("reinstate_contractor", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("reinstate_contractor", new { contractorId = Guid.NewGuid() })).ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("reinstate_contractor", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("reinstate_contractor", new { contractorId = Guid.Empty })).ShouldHaveFieldError("contractorId", "contractor_id.not_empty");

    [Fact]
    [Covers("reinstate_contractor", Case.Stale)]
    public async Task Execute_ContractorChangedSincePreview_ReturnsStale()
    {
        var contractorId = await CreateSuspended();
        var p = await Preview("reinstate_contractor", new { contractorId });
        await AddCertificate(contractorId);

        (await Execute("reinstate_contractor", new { contractorId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    private async Task<Guid> CreateSuspended()
    {
        var contractorId = await CreateContractor();
        await Do("suspend_contractor", new { contractorId });
        return contractorId;
    }
}
