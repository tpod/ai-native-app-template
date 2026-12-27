using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class ReopenRepairTests : RepairTestBase
{
    [Fact]
    [Covers("reopen_repair", Case.HappyPath)]
    public async Task PreviewAndExecute_Tenant_StartsTheDeadlineAgainWithoutTheOldInvestigation()
    {
        var repairId = await ReportAndFinish("possible_hazard");
        await Investigate(repairId);
        await Do("confirm_repair", new { repairId });
        Factory.Time.Advance(TimeSpan.FromDays(7));
        SignInAs(Tom);

        var (_, e) = await PreviewAndExecute("reopen_repair", new { repairId });

        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("assessed");
        DeadlineOf(ResultOf(e)).ShouldBe("investigate 2026-01-27T00:00");
        SignInAs(Priya);
        var repair = await GetRepair(repairId);
        repair.GetProperty("confirmed").GetBoolean().ShouldBeFalse();
        repair.GetProperty("investigation").ValueKind.ShouldBe(JsonValueKind.Null);
        repair.GetProperty("reportedAt").GetDateTimeOffset().ShouldBe(Monday);
    }

    [Fact]
    public async Task Execute_ReportedAsDanger_IsDueWithinHoursAgain()
    {
        var repairId = await ReportAndFinish("emergency", immediateDanger: true);
        Factory.Time.Advance(TimeSpan.FromDays(7));

        DeadlineOf(await Do("reopen_repair", new { repairId })).ShouldBe("make_safe 2026-01-13T00:00");
    }

    [Fact]
    public async Task Execute_AssessedAsBefore_GetsTheDeadlineOfThatAnswer()
    {
        var repairId = await ReportAndFinish();
        Factory.Time.Advance(TimeSpan.FromDays(7));
        await Do("reopen_repair", new { repairId });

        DeadlineOf(await Assess(repairId, "routine")).ShouldBe("repair 2026-02-10T00:00");
    }

    [Fact]
    [Covers("reopen_repair", "repair.wrong_status")]
    public async Task Preview_Closed_ReturnsWrongStatus()
    {
        var repairId = await ReportAndFinish();
        await Do("close_repair", new { repairId });

        (await Preview("reopen_repair", new { repairId })).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("reopen_repair", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("reopen_repair", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("reopen_repair", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("reopen_repair", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    [Covers("reopen_repair", Case.Stale)]
    public async Task Execute_ClosedSincePreview_ReturnsStale()
    {
        var repairId = await ReportAndFinish();
        var p = await Preview("reopen_repair", new { repairId });
        await Do("close_repair", new { repairId });

        (await Execute("reopen_repair", new { repairId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
