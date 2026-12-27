using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class ConfirmRepairTests : RepairTestBase
{
    [Fact]
    [Covers("confirm_repair", Case.HappyPath)]
    public async Task PreviewAndExecute_Tenant_ConfirmsAndLeavesClosingToAnOfficer()
    {
        var repairId = await ReportAndFinish();
        SignInAs(Tom);

        var (_, e) = await PreviewAndExecute("confirm_repair", new { repairId });

        e.ShouldSucceed();
        var repair = await GetRepair(repairId);
        repair.GetProperty("confirmed").GetBoolean().ShouldBeTrue();
        repair.GetProperty("status").GetString().ShouldBe("work_done");
        (await Preview("close_repair", new { repairId })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Preview_AnotherTenant_IsForbidden()
    {
        var repairId = await ReportAndFinish();
        SignInAs(Factory.AdminId);
        var tara = CreateTenant("tara");
        await MoveIn(HomeId, tara);
        SignInAs(tara);

        // Living there is not enough: it is tom's repair.
        (await Preview("confirm_repair", new { repairId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("confirm_repair", "repair.wrong_status")]
    public async Task Preview_WorkNotDone_ReturnsWrongStatus()
        => (await Preview("confirm_repair", new { repairId = await Report() })).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    [Covers("confirm_repair", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("confirm_repair", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("confirm_repair", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("confirm_repair", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    [Covers("confirm_repair", Case.Stale)]
    public async Task Execute_ConfirmedSincePreview_ReturnsStale()
    {
        var repairId = await ReportAndFinish();
        var p = await Preview("confirm_repair", new { repairId });
        await Do("confirm_repair", new { repairId });

        (await Execute("confirm_repair", new { repairId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
