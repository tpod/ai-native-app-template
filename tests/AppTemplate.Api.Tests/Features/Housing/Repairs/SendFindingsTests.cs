using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class SendFindingsTests : RepairTestBase
{
    private async Task<Guid> Investigated()
    {
        var repairId = await Report();
        await Assess(repairId, "possible_hazard");
        await Investigate(repairId);
        return repairId;
    }

    [Fact]
    [Covers("send_findings", Case.HappyPath)]
    public async Task PreviewAndExecute_Investigated_ShowsTheFindingsToTheTenant()
    {
        var repairId = await Investigated();
        SignInAs(Tom);
        (await GetRepair(repairId)).GetProperty("investigation").ValueKind.ShouldBe(JsonValueKind.Null);
        SignInAs(Priya);

        var (p, e) = await PreviewAndExecute("send_findings", new { repairId });

        p.Body.GetProperty("summary").GetString().ShouldBe("Give the findings to the tenant.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("findingsDueAt").GetString().ShouldBeNull();
        SignInAs(Tom);
        (await GetRepair(repairId)).GetProperty("investigation").GetProperty("findings").GetString().ShouldBe("Mould behind the wardrobe.");
    }

    [Fact]
    [Covers("send_findings", "repair.findings_already_sent")]
    public async Task Preview_Twice_ReturnsAlreadySent()
    {
        var repairId = await Investigated();
        await Do("send_findings", new { repairId });

        (await Preview("send_findings", new { repairId })).ShouldFailWith("repair.findings_already_sent", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("send_findings", "repair.not_investigated")]
    public async Task Preview_NoInvestigation_ReturnsNotInvestigated()
        => (await Preview("send_findings", new { repairId = await Report() })).ShouldFailWith("repair.not_investigated", HttpStatusCode.Conflict);

    [Fact]
    [Covers("send_findings", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyReportedIt_IsForbidden()
        => (await Preview("send_findings", new { repairId = await ReportAsOfficerOfNoBuilding() })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);

    [Fact]
    [Covers("send_findings", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("send_findings", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("send_findings", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("send_findings", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    [Covers("send_findings", Case.Stale)]
    public async Task Execute_SentSincePreview_ReturnsStale()
    {
        var repairId = await Investigated();
        var p = await Preview("send_findings", new { repairId });
        await Do("send_findings", new { repairId });

        (await Execute("send_findings", new { repairId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
