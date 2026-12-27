using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class ListContractorsTests : HousingTestBase
{
    [Fact]
    [Covers("list_contractors", Case.HappyPath)]
    public async Task Query_Officer_SeesHowLongEachKindIsCovered()
    {
        var dampco = await CreateContractor("Dampco Ltd");
        await AddCertificate(dampco, "gas_registration", "2025-03-31");
        await AddCertificate(dampco, "gas_registration", "2026-03-31");
        await AddCertificate(dampco, "liability_insurance", "2025-06-30");
        await CreateContractor("aqua Fix");
        SignInAs(await CreateOfficer("priya"));

        var q = await Query("list_contractors", new { });

        q.ShouldSucceed();
        TextsOf(q, "name").ShouldBe(["aqua Fix", "Dampco Ltd"]);
        TextsOf(q, "gasRegisteredUntil").ShouldBe([null, "2026-03-31"]);
        TextsOf(q, "insuredUntil").ShouldBe([null, "2025-06-30"]);
    }

    [Fact]
    public async Task Query_StatusAndSearch_FilterTheList()
    {
        await CreateContractor("Dampco Ltd");
        await CreateContractor("Aqua Fix");
        await Do("suspend_contractor", new { contractorId = await CreateContractor("Dampness Direct") });

        TextsOf(await Query("list_contractors", new { search = "damp", status = new[] { "active" } }), "name").ShouldBe(["Dampco Ltd"]);
    }

    [Fact]
    [Covers("list_contractors", "validation.failed")]
    public async Task Query_UndefinedStatus_ReturnsValidationFailed()
        => (await Query("list_contractors", new { status = new[] { 7 } })).ShouldHaveFieldError("status[0]", "status.enum");
}

public sealed class GetContractorTests : HousingTestBase
{
    [Fact]
    [Covers("get_contractor", Case.HappyPath)]
    public async Task Query_ExistingContractor_ReturnsLongestCertificateOfEachKindFirst()
    {
        var contractorId = await CreateContractor();
        await AddCertificate(contractorId, "liability_insurance", "2026-06-30");
        await AddCertificate(contractorId, "gas_registration", "2025-03-31");
        await AddCertificate(contractorId, "gas_registration", "2026-03-31");
        await CreateContractorUser("dan", contractorId);
        await CreateContractorUser("carol", contractorId);

        var q = await Query("get_contractor", new { contractorId });

        q.ShouldSucceed();
        q.Body.GetProperty("certificates").EnumerateArray().Select(c => c.GetProperty("validUntil").GetString())
            .ShouldBe(["2026-03-31", "2025-03-31", "2026-06-30"]);
        q.Body.GetProperty("users").EnumerateArray().Select(u => u.GetProperty("name").GetString()).ShouldBe(["carol", "dan"]);
    }

    [Fact]
    [Covers("get_contractor", "contractor.not_found")]
    public async Task Query_UnknownContractor_ReturnsNotFound()
        => (await Query("get_contractor", new { contractorId = Guid.NewGuid() })).ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_contractor", "validation.failed")]
    public async Task Query_EmptyId_ReturnsNotEmpty()
        => (await Query("get_contractor", new { contractorId = Guid.Empty })).ShouldHaveFieldError("contractorId", "contractor_id.not_empty");

    [Fact]
    public async Task Query_ContractorsOwnUser_IsForbidden()
    {
        var contractorId = await CreateContractor();
        SignInAs(await CreateContractorUser("carol", contractorId));

        (await Query("get_contractor", new { contractorId })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }
}
