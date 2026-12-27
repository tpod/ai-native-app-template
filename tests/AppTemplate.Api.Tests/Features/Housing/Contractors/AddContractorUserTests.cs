using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class AddContractorUserTests : HousingTestBase
{
    [Fact]
    [Covers("add_contractor_user", Case.HappyPath)]
    public async Task PreviewAndExecute_UserWithTheRole_IsListedByName()
    {
        var contractorId = await CreateContractor();
        var userId = Factory.CreateUser("carol", Role.Contractor);

        var (p, e) = await PreviewAndExecute("add_contractor_user", new { contractorId, userId });

        p.Body.GetProperty("summary").GetString().ShouldBe("Let 'carol' sign in for 'Dampco Ltd'.");
        e.ShouldSucceed();
        var user = (await Query("get_contractor", new { contractorId })).Body.GetProperty("users").EnumerateArray().ShouldHaveSingleItem();
        user.GetProperty("id").GetGuid().ShouldBe(userId);
        user.GetProperty("name").GetString().ShouldBe("carol");
    }

    [Fact]
    public async Task Preview_UserAlready_WarnsAndChangesNothing()
    {
        var contractorId = await CreateContractor();
        var userId = await CreateContractorUser("carol", contractorId);

        var p = await Preview("add_contractor_user", new { contractorId, userId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("contractor.unchanged");
    }

    [Fact]
    [Covers("add_contractor_user", "user.role_missing")]
    public async Task Preview_UserWithoutTheRole_ReturnsRoleMissing()
        => (await Preview("add_contractor_user", new { contractorId = await CreateContractor(), userId = CreateTenant("tom") }))
            .ShouldFailWith("user.role_missing", HttpStatusCode.Conflict);

    [Fact]
    [Covers("add_contractor_user", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("add_contractor_user", new { contractorId = Guid.NewGuid(), userId = Factory.AdminId }))
            .ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("add_contractor_user", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("add_contractor_user", new { contractorId = await CreateContractor(), userId = Guid.NewGuid() }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("add_contractor_user", "validation.failed")]
    public async Task Preview_EmptyUserId_ReturnsNotEmpty()
        => (await Preview("add_contractor_user", new { contractorId = Guid.NewGuid(), userId = Guid.Empty }))
            .ShouldHaveFieldError("userId", "user_id.not_empty");

    [Fact]
    [Covers("add_contractor_user", Case.Stale)]
    public async Task Execute_ContractorChangedSincePreview_ReturnsStale()
    {
        var input = new { contractorId = await CreateContractor(), userId = Factory.CreateUser("carol", Role.Contractor) };
        var p = await Preview("add_contractor_user", input);
        await AddCertificate(input.contractorId);

        (await Execute("add_contractor_user", input, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
