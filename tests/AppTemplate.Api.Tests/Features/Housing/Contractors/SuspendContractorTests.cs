using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class SuspendContractorTests : HousingTestBase
{
    [Fact]
    [Covers("suspend_contractor", Case.HappyPath)]
    public async Task PreviewAndExecute_Active_IsSuspended()
    {
        var (p, e) = await PreviewAndExecute("suspend_contractor", new { contractorId = await CreateContractor() });

        p.Body.GetProperty("summary").GetString().ShouldBe("Suspend contractor 'Dampco Ltd'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("suspended");
    }

    [Fact]
    public async Task Preview_SuspendedAlready_WarnsAndChangesNothing()
    {
        var contractorId = await CreateContractor();
        await Do("suspend_contractor", new { contractorId });

        var p = await Preview("suspend_contractor", new { contractorId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("contractor.unchanged");
    }

    [Fact]
    [Covers("suspend_contractor", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("suspend_contractor", new { contractorId = Guid.NewGuid() })).ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("suspend_contractor", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("suspend_contractor", new { contractorId = Guid.Empty })).ShouldHaveFieldError("contractorId", "contractor_id.not_empty");

    [Fact]
    [Covers("suspend_contractor", Case.Stale)]
    public async Task Execute_ContractorChangedSincePreview_ReturnsStale()
    {
        var contractorId = await CreateContractor();
        var p = await Preview("suspend_contractor", new { contractorId });
        await AddCertificate(contractorId);

        (await Execute("suspend_contractor", new { contractorId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
