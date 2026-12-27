using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class RemoveContractorUserTests : HousingTestBase
{
    [Fact]
    [Covers("remove_contractor_user", Case.HappyPath)]
    public async Task PreviewAndExecute_User_IsRemoved()
    {
        var contractorId = await CreateContractor();
        var userId = await CreateContractorUser("carol", contractorId);

        var (p, e) = await PreviewAndExecute("remove_contractor_user", new { contractorId, userId });

        p.Body.GetProperty("summary").GetString().ShouldBe("Stop 'carol' signing in for 'Dampco Ltd'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("userIds").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Preview_NotAUser_WarnsAndChangesNothing()
    {
        var p = await Preview("remove_contractor_user", new { contractorId = await CreateContractor(), userId = Factory.AdminId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("contractor.unchanged");
    }

    [Fact]
    [Covers("remove_contractor_user", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("remove_contractor_user", new { contractorId = Guid.NewGuid(), userId = Factory.AdminId }))
            .ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("remove_contractor_user", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("remove_contractor_user", new { contractorId = await CreateContractor(), userId = Guid.NewGuid() }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("remove_contractor_user", "validation.failed")]
    public async Task Preview_EmptyUserId_ReturnsNotEmpty()
        => (await Preview("remove_contractor_user", new { contractorId = Guid.NewGuid(), userId = Guid.Empty }))
            .ShouldHaveFieldError("userId", "user_id.not_empty");

    [Fact]
    [Covers("remove_contractor_user", Case.Stale)]
    public async Task Execute_ContractorChangedSincePreview_ReturnsStale()
    {
        var contractorId = await CreateContractor();
        var input = new { contractorId, userId = await CreateContractorUser("carol", contractorId) };
        var p = await Preview("remove_contractor_user", input);
        await AddCertificate(contractorId);

        (await Execute("remove_contractor_user", input, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
