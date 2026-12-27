using AppTemplate.Api.Auth.Dev;
using AppTemplate.Api.DemoData;
using AppTemplate.Api.Features.Buildings;
using AppTemplate.Api.Features.Contractors;
using AppTemplate.Api.Features.Repairs;
using AppTemplate.Api.Features.Users;
using AppTemplate.Api.Features.WorkOrders;
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.Users;
using AppTemplate.Domain.WorkOrders;

namespace AppTemplate.Api.Features.Homes;

/// <summary>
/// A small housing association: two buildings, the people who live and work there, three contractors, and a repair in
/// every stage. One repair is overdue. Sign in with the name of a person, such as <c>priya</c>, to see their side.
/// </summary>
/// <remarks>
/// The outbox delivers with the real clock. So that a visit or a finished job of weeks ago reaches its repair on that
/// day, the steps do what <see cref="RepairFollowsWorkOrder"/> would do, and the handler then finds nothing to change.
/// Only the last job of the list is left to the handler.
/// </remarks>
internal sealed class HousingDemoData : IDemoData
{
    public IReadOnlyList<DemoStep> Steps(DemoClock clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return [.. People(clock), .. Buildings(clock), .. Contractors(clock), .. EarlierRepairs(clock), .. TodaysRepairs(clock)];
    }

    private static IEnumerable<DemoStep> People(DemoClock clock)
    {
        (string Name, Role Role)[] people =
        [
            ("helen", Role.Admin), ("priya", Role.Officer), ("owen", Role.Officer),
            ("tom", Role.Tenant), ("jack", Role.Tenant), ("amina", Role.Tenant), ("nadia", Role.Tenant),
            ("rob", Role.Contractor), ("gita", Role.Contractor),
        ];
        for (var i = 0; i < people.Length; i++)
        {
            var (name, role) = people[i];
            yield return new(name, clock.At(-90, 9, i * 5), "register_user", _ => new RegisterUserInput(name, DevUsers.Issuer, name), nameof(User));
            yield return new($"{name}-role", clock.At(-90, 9, (i * 5) + 1), "grant_role", ids => new GrantRoleInput(ids[name], role));
            if (role != Role.Admin)
            {
                // Whoever signed in with this name before became an administrator, and would see everything.
                yield return new($"{name}-not-admin", clock.At(-90, 9, (i * 5) + 2), "revoke_role", ids => new RevokeRoleInput(ids[name], Role.Admin));
            }
        }
    }

    private static IEnumerable<DemoStep> Buildings(DemoClock clock)
    {
        yield return new("canal", clock.At(-89, 9), "create_building", _ => new CreateBuildingInput("Canal House", "1 Towpath Lane, Leeds LS1 4AB"), nameof(Building));
        yield return new("canal-officer", clock.At(-89, 9, 5), "add_building_officer", ids => new AddBuildingOfficerInput(ids["canal"], ids["priya"]));
        yield return new("mill", clock.At(-89, 9, 10), "create_building", _ => new CreateBuildingInput("Mill Court", "20 Weavers Row, Leeds LS9 8CD"), nameof(Building));
        yield return new("mill-officer", clock.At(-89, 9, 15), "add_building_officer", ids => new AddBuildingOfficerInput(ids["mill"], ids["owen"]));

        for (var flat = 1; flat <= 6; flat++)
        {
            var label = $"Flat {flat}";
            yield return new($"canal-{flat}", clock.At(-89, 10, flat), "add_home", ids => new AddHomeInput(ids["canal"], label), nameof(Home));
        }

        for (var flat = 1; flat <= 4; flat++)
        {
            var label = $"Flat {flat}";
            yield return new($"mill-{flat}", clock.At(-89, 11, flat), "add_home", ids => new AddHomeInput(ids["mill"], label), nameof(Home));
        }

        (string Tenant, string Home, int Since)[] tenancies = [("tom", "canal-1", -900), ("jack", "canal-3", -400), ("amina", "canal-4", -200), ("nadia", "mill-1", -650)];
        for (var i = 0; i < tenancies.Length; i++)
        {
            var (tenant, home, since) = tenancies[i];
            yield return new($"{tenant}-moves-in", clock.At(-89, 13, i * 5), "move_in_tenant", ids => new MoveInTenantInput(ids[home], ids[tenant], clock.Day(since)));
        }
    }

    private static IEnumerable<DemoStep> Contractors(DemoClock clock)
    {
        yield return new("harbour", clock.At(-88, 9), "create_contractor", _ => new CreateContractorInput("Harbour Property Services"), nameof(Contractor));
        yield return Certificate("harbour", CertificateKind.LiabilityInsurance, "PL-88412", validDays: 240, minute: 5);
        yield return new("harbour-user", clock.At(-88, 9, 10), "add_contractor_user", ids => new AddContractorUserInput(ids["harbour"], ids["rob"]));

        yield return new("kestrel", clock.At(-88, 9, 15), "create_contractor", _ => new CreateContractorInput("Kestrel Heating"), nameof(Contractor));
        yield return Certificate("kestrel", CertificateKind.GasRegistration, "GR-204518", validDays: 150, minute: 20);
        yield return Certificate("kestrel", CertificateKind.LiabilityInsurance, "PL-90177", validDays: 310, minute: 25);
        yield return new("kestrel-user", clock.At(-88, 9, 30), "add_contractor_user", ids => new AddContractorUserInput(ids["kestrel"], ids["gita"]));

        yield return new("quay", clock.At(-88, 9, 35), "create_contractor", _ => new CreateContractorInput("Old Quay Plumbing"), nameof(Contractor));
        yield return Certificate("quay", CertificateKind.GasRegistration, "GR-117093", validDays: -12, minute: 40);
        yield return Certificate("quay", CertificateKind.LiabilityInsurance, "PL-73350", validDays: 95, minute: 45);

        DemoStep Certificate(string firm, CertificateKind kind, string reference, int validDays, int minute)
            => new($"{firm}-{kind}", clock.At(-88, 9, minute), "add_certificate", ids => new AddCertificateInput(ids[firm], kind, reference, clock.Day(validDays)));
    }

    private static IEnumerable<DemoStep> EarlierRepairs(DemoClock clock)
    {
        // Closed: the whole way from the report to the tenant's answer.
        yield return Report("tap", clock.At(-60, 8, 40), "canal-1", "tom", RepairCategory.Plumbing, "The kitchen tap drips all day, also when it is closed tightly.");
        yield return Assess("tap", clock.At(-60, 10), RepairUrgency.Routine);
        yield return Order("tap", clock.At(-59, 9, 30), "harbour", "Replace the washers of the kitchen tap, or the tap.", 95m);
        yield return Plan("tap", clock.At(-59, 14), clock.At(-55, 10));
        yield return VisitKnown("tap", clock.At(-59, 14, 1));
        yield return Complete("tap", clock.At(-55, 11, 15));
        yield return WorkDone("tap", clock.At(-55, 11, 16));
        yield return new("tap-confirmed", clock.At(-54, 18), "confirm_repair", ids => new ConfirmRepairInput(ids["tap"]));
        yield return new("tap-closed", clock.At(-53, 9), "close_repair", ids => new CloseRepairInput(ids["tap"]));

        // Overdue: a possible hazard that nobody has investigated.
        yield return Report("damp", clock.At(-32, 19, 5), "canal-3", "jack", RepairCategory.DampAndMould, "Black mould on the bedroom wall. My son coughs at night.", healthRisk: true);
        yield return Assess("damp", clock.At(-31, 9), RepairUrgency.PossibleHazard);

        // Reported twice: the second report is cancelled.
        yield return Report("fan", clock.At(-14, 12), "canal-4", "amina", RepairCategory.Electrical, "The fan in the bathroom makes a noise and does not turn.");
        yield return Report("fan-again", clock.At(-14, 12, 10), "canal-4", "amina", RepairCategory.Electrical, "Bathroom fan is broken.");
        yield return Assess("fan", clock.At(-13, 9), RepairUrgency.Routine);
        yield return new("fan-again-cancelled", clock.At(-13, 9, 5), "cancel_repair", ids => new CancelRepairInput(ids["fan-again"]));
        yield return Order("fan", clock.At(-13, 9, 20), "harbour", "Replace the extractor fan in the bathroom.", 140m);
        yield return Plan("fan", clock.At(-12, 11), clock.At(-1, 9));
        yield return VisitKnown("fan", clock.At(-12, 11, 1));

        // A hazard that was found: the tenant has the findings, and the contractor comes in two days.
        yield return Report("mould", clock.At(-8, 9), "mill-1", "nadia", RepairCategory.DampAndMould, "Damp patch above the window that gets bigger, with mould.", healthRisk: true, inspection: true);
        yield return Assess("mould", clock.At(-8, 13), RepairUrgency.PossibleHazard);

        // Waits for the contractor to plan a visit.
        yield return Report("light", clock.At(-4, 17, 30), "mill-1", "nadia", RepairCategory.Electrical, "The light in the hall flickers.");
        yield return Assess("light", clock.At(-3, 9), RepairUrgency.Routine);
        yield return Order("light", clock.At(-3, 9, 10), "harbour", "Check the ceiling light in the hall and replace the fitting.", 80m);

        yield return new(
            "mould-investigated",
            clock.At(-1, 11),
            "record_investigation",
            ids => new RecordInvestigationInput(
                ids["mould"],
                InvestigationOutcome.SignificantHazard,
                PhysicalInspection: true,
                "Rain comes in where the seal above the window has failed. The plaster is wet and has mould. We will seal the window and treat the wall.",
                clock.Day(-1)));
        yield return new("mould-findings", clock.At(-1, 12), "send_findings", ids => new SendFindingsInput(ids["mould"]));
        yield return Order("mould", clock.At(-1, 12, 30), "harbour", "Seal the living room window from outside. Remove the mould and treat the plaster.", 380m);
        yield return Plan("mould", clock.At(-1, 14), clock.At(2, 10));
        yield return VisitKnown("mould", clock.At(-1, 14, 1));
    }

    private static IEnumerable<DemoStep> TodaysRepairs(DemoClock clock)
    {
        // An emergency, for the firm with a gas registration that is still valid.
        yield return Report("flue", clock.Now.AddMinutes(-180), "canal-1", "tom", RepairCategory.Gas, "The pipe of the boiler has come loose from the wall. The boiler is off now.", danger: true);
        yield return Assess("flue", clock.Now.AddMinutes(-170), RepairUrgency.Emergency);
        yield return Order("flue", clock.Now.AddMinutes(-160), "kestrel", "Refit the flue of the boiler and test it. The boiler is switched off.", 220m);

        // Nobody has looked at it yet.
        yield return Report("window", clock.Now.AddMinutes(-60), "canal-4", "amina", RepairCategory.Other, "The bedroom window does not close any more.");

        // The handler tells the repair, so its history shows how one change set off the next.
        yield return Complete("fan", clock.Now.AddMinutes(-30));
    }

    private static DemoStep Report(
        string key, DateTimeOffset at, string home, string tenant, RepairCategory category, string text, bool healthRisk = false, bool danger = false, bool inspection = false)
        => new(key, at, "report_repair", ids => new ReportRepairInput(ids[home], category, text, healthRisk, danger, inspection, ids[tenant]), nameof(Repair));

    private static DemoStep Assess(string repair, DateTimeOffset at, RepairUrgency urgency)
        => new($"{repair}-assessed", at, "assess_repair", ids => new AssessRepairInput(ids[repair], urgency));

    private static DemoStep Order(string repair, DateTimeOffset at, string firm, string instructions, decimal estimate)
        => new(JobOf(repair), at, "create_work_order", ids => new CreateWorkOrderInput(ids[repair], ids[firm], instructions, estimate), nameof(WorkOrder));

    private static DemoStep Plan(string repair, DateTimeOffset at, DateTimeOffset visitAt)
        => new($"{repair}-visit", at, "plan_visit", ids => new PlanVisitInput(ids[JobOf(repair)], visitAt));

    private static DemoStep VisitKnown(string repair, DateTimeOffset at)
        => new($"{repair}-visit-known", at, "record_visit", ids => new RecordVisitInput(ids[repair], ids[JobOf(repair)]));

    private static DemoStep Complete(string repair, DateTimeOffset at)
        => new($"{repair}-job-done", at, "complete_work_order", ids => new CompleteWorkOrderInput(ids[JobOf(repair)]));

    private static DemoStep WorkDone(string repair, DateTimeOffset at)
        => new($"{repair}-work-done", at, "record_work_done", ids => new RecordWorkDoneInput(ids[repair], ids[JobOf(repair)]));

    private static string JobOf(string repair) => $"{repair}-job";
}
