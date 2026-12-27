using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

/// <summary>
/// One home with the tenant tom and the officer priya; the test is signed in as priya. The clock stands at midnight in
/// London at the start of Monday 5 January 2026, so the week ahead has no bank holiday.
/// </summary>
public abstract class RepairTestBase : HousingTestBase
{
    protected static readonly DateTimeOffset Monday = new(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);

    protected Guid BuildingId { get; private set; }

    protected Guid HomeId { get; private set; }

    protected Guid Tom { get; private set; }

    protected Guid Priya { get; private set; }

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Settings["Settings:TimeZone"] = "Europe/London";
        return factory;
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Factory.Time.SetUtcNow(Monday);
        BuildingId = await CreateBuilding();
        HomeId = await AddHome(BuildingId, "Flat 12");
        Tom = CreateTenant("tom");
        await MoveIn(HomeId, Tom);
        Priya = await CreateOfficer("priya", BuildingId);
        SignInAs(Priya);
    }

    /// <summary>Reports a repair as tom, and goes back to priya.</summary>
    protected async Task<Guid> Report(bool healthRisk = false, bool immediateDanger = false, bool inspectionRequested = false, string category = "damp_and_mould")
    {
        SignInAs(Tom);
        var repair = await Do(
            "report_repair", new { homeId = HomeId, category, description = "Black spots by the window", healthRisk, immediateDanger, inspectionRequested });
        SignInAs(Priya);
        return repair.GetProperty("id").GetGuid();
    }

    protected Task<JsonElement> Assess(Guid repairId, string urgency) => Do("assess_repair", new { repairId, urgency });

    protected static object InvestigationOf(Guid repairId, string outcome = "significant_hazard", bool physicalInspection = true, string concludedOn = "2026-01-05")
        => new { repairId, outcome, physicalInspection, findings = "Mould behind the wardrobe.", concludedOn };

    protected Task<JsonElement> Investigate(Guid repairId, string outcome = "significant_hazard") => Do("record_investigation", InvestigationOf(repairId, outcome));

    /// <summary>A repair whose work is done.</summary>
    protected async Task<Guid> ReportAndFinish(string urgency = "routine", bool immediateDanger = false)
    {
        var repairId = await Report(immediateDanger: immediateDanger);
        await Assess(repairId, urgency);
        await Do("record_work_done", new { repairId });
        return repairId;
    }

    protected async Task<JsonElement> GetRepair(Guid repairId)
    {
        var answer = await Query("get_repair", new { repairId });
        answer.ShouldSucceed();
        return answer.Body;
    }

    /// <summary>An officer who is responsible for nothing here, but once reported this repair as a tenant of the building.</summary>
    protected async Task<Guid> ReportAsOfficerOfNoBuilding()
    {
        SignInAs(Factory.AdminId);
        var oscar = await CreateOfficerWhoLivesIn(HomeId, "oscar");
        SignInAs(oscar);
        var repair = await Do("report_repair", new { homeId = HomeId, category = "heating", description = "Cold radiator" });
        return repair.GetProperty("id").GetGuid();
    }

    /// <summary>The deadline of an answer as "make_safe 2026-01-06T00:00".</summary>
    protected static string DeadlineOf(JsonElement repair)
        => $"{repair.GetProperty("dueFor").GetString()} {repair.GetProperty("dueAt").GetDateTimeOffset().UtcDateTime:yyyy-MM-ddTHH:mm}";
}
