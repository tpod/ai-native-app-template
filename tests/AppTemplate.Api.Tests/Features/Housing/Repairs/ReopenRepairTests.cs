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
    public async Task Preview_FindingsNotSentYet_ShowsThemToTheOfficerOnly()
    {
        var repairId = await ReportAndFinish("possible_hazard");
        await Investigate(repairId);

        var officer = await Preview("reopen_repair", new { repairId });
        SignInAs(Tom);
        var tenant = await Preview("reopen_repair", new { repairId });

        officer.Body.GetRawText().ShouldContain("Mould behind the wardrobe.");
        tenant.ShouldSucceed();
        tenant.Body.GetRawText().ShouldNotContain("Mould behind the wardrobe.");
        var before = tenant.Body.GetProperty("changes").EnumerateArray()
            .ToDictionary(c => c.GetProperty("field").GetString()!, c => c.GetProperty("before").ToString());
        foreach (var field in new[] { "findings", "findingsDueAt", "investigatedOn", "outcome", "physicalInspection" })
        {
            before[field].ShouldBe("withheld", field);
        }
    }

    [Fact]
    public async Task Preview_FindingsSent_ShowsThemToTheTenant()
    {
        var repairId = await ReportAndFinish("possible_hazard");
        await Investigate(repairId);
        await Do("send_findings", new { repairId });
        SignInAs(Tom);

        (await Preview("reopen_repair", new { repairId })).Body.GetRawText().ShouldContain("Mould behind the wardrobe.");
    }

    [Fact]
    public async Task Execute_Investigated_KeepsTheFindingsInHistory()
    {
        var repairId = await ReportAndFinish("possible_hazard");
        await Investigate(repairId);

        await Do("reopen_repair", new { repairId });

        var history = await Query("get_history", new { aggregateType = "Repair", aggregateId = repairId });
        history.Body.EnumerateArray().Single(e => e.GetProperty("eventType").GetString() == "repair.investigated")
            .GetProperty("payload").GetProperty("findings").GetString().ShouldBe("Mould behind the wardrobe.");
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
