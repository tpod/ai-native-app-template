using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class CreateWorkOrderTests : WorkOrderTestBase
{
    [Fact]
    [Covers("create_work_order", Case.HappyPath)]
    public async Task PreviewAndExecute_AssessedRepair_TakesOverItsDeadline()
    {
        var repairId = await ReportAndAssess();

        var (p, e) = await PreviewAndExecute("create_work_order", OrderFor(repairId));

        p.Body.GetProperty("summary").GetString().ShouldBe("Give 'Dampco Ltd' a new job.");
        p.Body.GetProperty("warnings").GetArrayLength().ShouldBe(0);
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("assigned");
        ResultOf(e).GetProperty("estimate").GetDecimal().ShouldBe(420m);
        ResultOf(e).GetProperty("dueOn").GetString().ShouldBe((await GetRepair(repairId)).GetProperty("dueOn").GetString());
        e.Body.GetProperty("aggregates").EnumerateArray().Select(a => a.GetProperty("type").GetString()).ShouldBe(["Repair", "WorkOrder"], ignoreOrder: true);
    }

    [Fact]
    [Covers("create_work_order", "contractor.gas_registration")]
    [Covers("create_work_order", "rule.blocked")]
    public async Task Preview_GasRepairAndNoGasRegistration_IsBlocked()
    {
        var electrician = await CreateInsuredContractor("Sparks Ltd");
        var repairId = await ReportAndAssess(category: "gas");

        // The caller does not say that it is gas work. The category does.
        BlockingRulesOf(await Preview("create_work_order", OrderFor(repairId, electrician))).ShouldBe(["contractor.gas_registration"]);

        (await Preview("create_work_order", OrderFor(repairId))).ShouldSucceed();
    }

    [Fact]
    public async Task Preview_GasWorkOnTheLastDayOfTheRegistration_IsPossible()
    {
        var contractor = await CreateInsuredContractor("Lastday Ltd");
        SignInAs(Factory.AdminId);
        await AddCertificate(contractor, validUntil: "2026-01-05");
        SignInAs(Priya);
        var input = OrderFor(await ReportAndAssess(), contractor, gasWork: true);

        (await Preview("create_work_order", input)).ShouldSucceed();

        Factory.Time.Advance(TimeSpan.FromDays(1));
        BlockingRulesOf(await Preview("create_work_order", input)).ShouldBe(["contractor.gas_registration"]);
    }

    [Fact]
    [Covers("create_work_order", "contractor.liability_insurance")]
    public async Task Preview_InsuranceExpired_IsBlocked()
    {
        var contractor = await CreateInsuredContractor("Lapsed Ltd", insuredUntil: "2026-01-04");

        BlockingRulesOf(await Preview("create_work_order", OrderFor(await ReportAndAssess(), contractor))).ShouldBe(["contractor.liability_insurance"]);
    }

    [Fact]
    [Covers("create_work_order", "contractor.suspended")]
    public async Task Preview_Suspended_IsBlockedAndSaidByCheckRules()
    {
        var repairId = await ReportAndAssess();
        await DoAsAdmin("suspend_contractor", new { contractorId = ContractorId });

        BlockingRulesOf(await Preview("create_work_order", OrderFor(repairId))).ShouldBe(["contractor.suspended"]);

        var rules = await Query("check_rules", new { aggregateType = "Contractor", aggregateId = ContractorId });
        rules.ShouldSucceed();
        rules.Body.GetRawText().ShouldContain("contractor.suspended");
        rules.Body.GetRawText().ShouldContain("\"broken\"");
    }

    [Fact]
    [Covers("create_work_order", "contractor.open_jobs")]
    public async Task Preview_AsManyJobsAsTheLimit_Warns()
    {
        await DoAsAdmin("change_setting", new { name = "contractor.open_job_limit", value = "1", level = "contractor", scopeId = ContractorId });
        await ReportAndOrder();

        WarnedRulesOf(await Preview("create_work_order", OrderFor(await ReportAndAssess()))).ShouldBe(["contractor.open_jobs"]);
    }

    [Fact]
    [Covers("create_work_order", "repair.recently_fixed")]
    public async Task Preview_SameProblemFixedLately_WarnsUntilThePeriodIsOver()
    {
        await Do("close_repair", new { repairId = await ReportAndFinish() });
        var input = OrderFor(await ReportAndAssess());
        var other = OrderFor(await ReportAndAssess(category: "plumbing"));

        WarnedRulesOf(await Preview("create_work_order", input)).ShouldBe(["repair.recently_fixed"]);
        WarnedRulesOf(await Preview("create_work_order", other)).ShouldBeEmpty();

        Factory.Time.Advance(TimeSpan.FromDays(90));
        WarnedRulesOf(await Preview("create_work_order", input)).ShouldBeEmpty();
    }

    [Fact]
    [Covers("create_work_order", "work_order.cost_limit")]
    [Covers("create_work_order", "rule.acknowledgement_required")]
    public async Task Execute_AboveTheLimit_NeedsAReason()
    {
        var repairId = await ReportAndAssess();
        WarnedRulesOf(await Preview("create_work_order", OrderFor(repairId, estimate: 500m))).ShouldBeEmpty();
        var input = OrderFor(repairId, estimate: 500.01m);

        var p = await Preview("create_work_order", input);
        WarnedRulesOf(p).ShouldBe(["work_order.cost_limit"]);
        (await Execute("create_work_order", input, TokenOf(p))).ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);

        var acknowledged = new
        {
            repairId, contractorId = ContractorId, instructions = "Treat the mould and seal the window.", estimate = 500.01m, gasWork = false,
            acknowledgedRules = new[] { "work_order.cost_limit" },
        };
        (await Execute("create_work_order", acknowledged, TokenOf(p), "The whole wall must be opened")).ShouldSucceed();
    }

    [Fact]
    [Covers("create_work_order", "work_order.cost_cap")]
    public async Task Preview_AboveTheCap_IsBlocked()
    {
        var repairId = await ReportAndAssess();

        BlockingRulesOf(await Preview("create_work_order", OrderFor(repairId, estimate: 10_000.01m))).ShouldBe(["work_order.cost_cap"]);
        WarnedRulesOf(await Preview("create_work_order", OrderFor(repairId, estimate: 10_000m))).ShouldBe(["work_order.cost_limit"]);
    }

    [Fact]
    [Covers("create_work_order", "repair.wrong_status")]
    public async Task Preview_NotAssessedYet_ReturnsWrongStatus()
        => (await Preview("create_work_order", OrderFor(await Report()))).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    [Covers("create_work_order", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("create_work_order", OrderFor(Guid.NewGuid()))).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("create_work_order", "contractor.not_found")]
    public async Task Preview_UnknownContractor_ReturnsNotFound()
        => (await Preview("create_work_order", OrderFor(await ReportAndAssess(), Guid.NewGuid()))).ShouldFailWith("contractor.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("create_work_order", "auth.record_forbidden")]
    public async Task Preview_OfficerOfAnotherBuilding_IsForbidden()
    {
        var repairId = await ReportAndAssess();
        SignInAs(await CreateOutsider());

        (await Preview("create_work_order", OrderFor(repairId))).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Theory]
    [Covers("create_work_order", "validation.failed")]
    [InlineData("-1", "estimate.out_of_range")]
    [InlineData("1000000.01", "estimate.out_of_range")]
    [InlineData("10.005", "estimate.too_precise")]
    public async Task Preview_ImpossibleEstimate_ReturnsFieldError(string estimate, string code)
        => (await Preview("create_work_order", OrderFor(Guid.NewGuid(), estimate: decimal.Parse(estimate, System.Globalization.CultureInfo.InvariantCulture))))
            .ShouldHaveFieldError("estimate", code);

    [Fact]
    [Covers("create_work_order", Case.Stale)]
    public async Task Execute_SuspendedSincePreview_ReturnsStale()
    {
        var input = OrderFor(await ReportAndAssess());
        var p = await Preview("create_work_order", input);
        await DoAsAdmin("suspend_contractor", new { contractorId = ContractorId });

        (await Execute("create_work_order", input, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
