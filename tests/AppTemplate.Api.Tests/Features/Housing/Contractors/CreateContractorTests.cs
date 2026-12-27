using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Contractors;

public sealed class CreateContractorTests : HousingTestBase
{
    [Fact]
    [Covers("create_contractor", Case.HappyPath)]
    public async Task PreviewAndExecute_NewName_CreatesAnActiveContractor()
    {
        var (p, e) = await PreviewAndExecute("create_contractor", new { name = " Dampco Ltd " });

        p.Body.GetProperty("summary").GetString().ShouldBe("Add contractor 'Dampco Ltd'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("name").GetString().ShouldBe("Dampco Ltd");
        ResultOf(e).GetProperty("status").GetString().ShouldBe("active");
    }

    [Fact]
    [Covers("create_contractor", "contractor.name_taken")]
    public async Task Preview_NameOfASuspendedContractor_ReturnsNameTaken()
    {
        var existing = await CreateContractor("Dampco Ltd");
        await Do("suspend_contractor", new { contractorId = existing });

        var p = await Preview("create_contractor", new { name = "DAMPCO ltd" });

        p.ShouldFailWith("contractor.name_taken", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("existingContractorId").GetGuid().ShouldBe(existing);
    }

    [Fact]
    [Covers("create_contractor", "validation.failed")]
    public async Task Preview_BlankName_ReturnsFieldError()
        => (await Preview("create_contractor", new { name = " " })).ShouldHaveFieldError("name", "contractor_name.empty");

    [Fact]
    [Covers("create_contractor", Case.Stale)]
    public async Task Execute_SameNameCreatedSincePreview_ReturnsStale()
    {
        var input = new { name = "Dampco Ltd" };
        var p = await Preview("create_contractor", input);
        await CreateContractor("Dampco Ltd");

        var e = await Execute("create_contractor", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }

    [Fact]
    public async Task Preview_Officer_IsForbidden()
    {
        SignInAs(await CreateOfficer("priya"));

        (await Preview("create_contractor", new { name = "Dampco Ltd" })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }
}
