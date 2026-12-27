using System.Text.Json;
using AppTemplate.Api.Tests.Features.Housing.Repairs;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

/// <summary>
/// What <see cref="RepairTestBase"/> has, plus the firm Dampco with both certificates and its user rob. The test is
/// signed in as the officer priya.
/// </summary>
public abstract class WorkOrderTestBase : RepairTestBase
{
    /// <summary>Three days ahead at a decent hour, so no rule about visits is broken.</summary>
    protected const string Thursday = "2026-01-08T10:00:00+00:00";

    protected Guid ContractorId { get; private set; }

    protected Guid Rob { get; private set; }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        ContractorId = await CreateInsuredContractor("Dampco Ltd");
        SignInAs(Factory.AdminId);
        await AddCertificate(ContractorId);
        Rob = await CreateContractorUser("rob", ContractorId);
        SignInAs(Priya);
    }

    /// <summary>Signs in as the administrator for it, and goes back to priya.</summary>
    protected async Task<Guid> CreateInsuredContractor(string name, string insuredUntil = "2026-12-31")
    {
        SignInAs(Factory.AdminId);
        var id = await CreateContractor(name);
        await AddCertificate(id, "liability_insurance", insuredUntil);
        SignInAs(Priya);
        return id;
    }

    protected async Task DoAsAdmin(string action, object input)
    {
        SignInAs(Factory.AdminId);
        await Do(action, input);
        SignInAs(Priya);
    }

    /// <summary>A repair that a contractor can work on.</summary>
    protected async Task<Guid> ReportAndAssess(string urgency = "routine", string category = "damp_and_mould")
    {
        var repairId = await Report(category: category);
        await Assess(repairId, urgency);
        return repairId;
    }

    protected object OrderFor(Guid repairId, Guid? contractorId = null, decimal estimate = 420m, bool gasWork = false)
        => new { repairId, contractorId = contractorId ?? ContractorId, instructions = "Treat the mould and seal the window.", estimate, gasWork };

    protected async Task<Guid> CreateOrder(Guid repairId, Guid? contractorId = null)
        => (await Do("create_work_order", OrderFor(repairId, contractorId))).GetProperty("id").GetGuid();

    /// <summary>A job for a routine repair.</summary>
    protected async Task<(Guid RepairId, Guid OrderId)> ReportAndOrder()
    {
        var repairId = await ReportAndAssess();
        return (repairId, await CreateOrder(repairId));
    }

    protected async Task<JsonElement> GetOrder(Guid workOrderId)
    {
        var answer = await Query("get_work_order", new { workOrderId });
        answer.ShouldSucceed();
        return answer.Body;
    }

    /// <summary>An officer of another building, who sees nothing here.</summary>
    protected async Task<Guid> CreateOutsider()
    {
        SignInAs(Factory.AdminId);
        var outsider = await CreateOfficer("olga", await CreateBuilding("Tower Court"));
        SignInAs(Priya);
        return outsider;
    }

    /// <summary>The ids of the soft rules that the preview warns about.</summary>
    protected static List<string?> WarnedRulesOf(ApiResponse preview)
    {
        preview.ShouldSucceed();
        return [.. preview.Body.GetProperty("warnings").EnumerateArray().Select(w => w.GetProperty("code").GetString())];
    }

    protected static List<string?> BlockingRulesOf(ApiResponse answer)
    {
        answer.ShouldFailWith("rule.blocked");
        return [.. answer.Body.GetProperty("details").GetProperty("rules").EnumerateArray().Select(r => r.GetProperty("id").GetString())];
    }
}
