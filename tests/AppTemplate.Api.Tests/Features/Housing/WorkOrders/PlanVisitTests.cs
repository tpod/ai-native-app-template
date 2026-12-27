using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class PlanVisitTests : WorkOrderTestBase
{
    [Fact]
    [Covers("plan_visit", Case.HappyPath)]
    public async Task PreviewAndExecute_ByTheContractor_PlansTheVisit()
    {
        var (_, workOrderId) = await ReportAndOrder();
        SignInAs(Rob);

        var (p, e) = await PreviewAndExecute("plan_visit", new { workOrderId, visitAt = Thursday });

        WarnedRulesOf(p).ShouldBeEmpty();
        p.Body.GetProperty("summary").GetString().ShouldBe("Plan the visit for Thursday 8 January 2026, 10:00.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("planned");
        ResultOf(e).GetProperty("visitAt").GetDateTimeOffset().ShouldBe(DateTimeOffset.Parse(Thursday, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Preview_SameTimeAgain_ChangesNothing()
    {
        var (_, workOrderId) = await ReportAndOrder();
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });

        // The same moment, written with another offset.
        var p = await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-08T11:00:00+01:00" });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("plan_visit", "contractor.gas_registration")]
    [Covers("plan_visit", "rule.blocked")]
    public async Task Preview_RegistrationExpiredByTheDayOfTheVisit_IsBlocked()
    {
        var plumber = await CreateInsuredContractor("Pipes Ltd");
        SignInAs(Factory.AdminId);
        await AddCertificate(plumber, validUntil: "2026-01-07");
        SignInAs(Priya);
        var workOrderId = await CreateOrder(await ReportAndAssess(category: "gas"), plumber);

        (await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-07T10:00:00Z" })).ShouldSucceed();
        BlockingRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = Thursday })).ShouldBe(["contractor.gas_registration"]);
    }

    [Fact]
    [Covers("plan_visit", "contractor.liability_insurance")]
    public async Task Preview_InsuranceExpiredByTheDayOfTheVisit_IsBlocked()
    {
        var contractor = await CreateInsuredContractor("Shortcover Ltd", insuredUntil: "2026-01-07");
        var workOrderId = await CreateOrder(await ReportAndAssess(), contractor);

        BlockingRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = Thursday })).ShouldBe(["contractor.liability_insurance"]);
    }

    [Fact]
    [Covers("plan_visit", "work_order.visit_after_deadline")]
    public async Task Preview_AfterTheDeadline_Warns()
    {
        var repairId = await ReportAndAssess("possible_hazard");
        await Investigate(repairId);
        var workOrderId = await CreateOrder(repairId);

        // Five working days after Monday the 5th end with the 12th.
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-12T16:00:00Z" })).ShouldBeEmpty();
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-13T10:00:00Z" })).ShouldBe(["work_order.visit_after_deadline"]);
    }

    [Fact]
    [Covers("plan_visit", "work_order.visit_notice")]
    [Covers("plan_visit", "rule.acknowledgement_required")]
    public async Task Preview_ShortNotice_WarnsUnlessTheTenantAgreed()
    {
        var (_, workOrderId) = await ReportAndOrder();
        Factory.Time.Advance(TimeSpan.FromHours(12));

        var tooSoon = new { workOrderId, visitAt = "2026-01-06T11:59:00Z" };
        var p = await Preview("plan_visit", tooSoon);
        WarnedRulesOf(p).ShouldBe(["work_order.visit_notice"]);
        (await Execute("plan_visit", tooSoon, TokenOf(p))).ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-06T12:00:00Z" })).ShouldBeEmpty();
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-06T11:59:00Z", tenantAgreed = true })).ShouldBeEmpty();
    }

    [Fact]
    [Covers("plan_visit", "work_order.visit_hours")]
    public async Task Preview_EarlyInTheMorning_WarnsUnlessTheTenantAgreed()
    {
        var (_, workOrderId) = await ReportAndOrder();

        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-08T07:59:00Z" })).ShouldBe(["work_order.visit_hours"]);
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-08T08:00:00Z" })).ShouldBeEmpty();
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-08T07:59:00Z", tenantAgreed = true })).ShouldBeEmpty();
    }

    [Fact]
    public async Task Preview_InSummer_JudgesTheHourOnTheClockInLondon()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 7, 6, 8, 0, 0, TimeSpan.Zero));
        var (_, workOrderId) = await ReportAndOrder();

        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-07-09T07:00:00Z" })).ShouldBeEmpty();
        WarnedRulesOf(await Preview("plan_visit", new { workOrderId, visitAt = "2026-07-09T06:59:00Z" })).ShouldBe(["work_order.visit_hours"]);
    }

    [Fact]
    [Covers("plan_visit", "work_order.visit_in_past")]
    public async Task Preview_MomentThatHasPassed_IsRefused()
    {
        var (_, workOrderId) = await ReportAndOrder();

        (await Preview("plan_visit", new { workOrderId, visitAt = "2026-01-04T10:00:00Z" })).ShouldFailWith("work_order.visit_in_past", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("plan_visit", "work_order.finished")]
    public async Task Preview_JobIsDone_ReturnsFinished()
    {
        var (_, workOrderId) = await ReportAndOrder();
        await Do("complete_work_order", new { workOrderId });

        (await Preview("plan_visit", new { workOrderId, visitAt = Thursday })).ShouldFailWith("work_order.finished", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("plan_visit", "work_order.not_found")]
    public async Task Preview_UnknownWorkOrder_ReturnsNotFound()
        => (await Preview("plan_visit", new { workOrderId = Guid.NewGuid(), visitAt = Thursday })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("plan_visit", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("plan_visit", new { workOrderId = Guid.Empty, visitAt = Thursday })).ShouldHaveFieldError("workOrderId", "work_order_id.not_empty");

    [Fact]
    [Covers("plan_visit", Case.Stale)]
    public async Task Execute_CancelledSincePreview_ReturnsStale()
    {
        var (_, workOrderId) = await ReportAndOrder();
        var p = await Preview("plan_visit", new { workOrderId, visitAt = Thursday });
        await Do("cancel_work_order", new { workOrderId });

        (await Execute("plan_visit", new { workOrderId, visitAt = Thursday }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
