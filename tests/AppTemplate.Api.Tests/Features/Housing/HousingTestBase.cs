using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing;

/// <summary>
/// Setup steps shared by the tests of the housing example. Each step runs a real action through preview and execute, as
/// whoever is signed in; a test starts as the administrator, who may do everything. The clock stands at 1 January 2026.
/// </summary>
public abstract class HousingTestBase : ApiTestBase
{
    protected const string Today = "2026-01-01";
    protected const string Tomorrow = "2026-01-02";

    // No fixtures: these tests exercise only the real app's actions.
    protected override ApiFactory CreateFactory() => new(includeFixtures: false);

    /// <summary>The <c>result</c> of a successful execute.</summary>
    protected static JsonElement ResultOf(ApiResponse execute) => execute.Body.GetProperty("result");

    /// <summary>The <c>details.reason</c> of a <c>preview.stale</c> error.</summary>
    protected static string? StaleReasonOf(ApiResponse execute) => execute.Body.GetProperty("details").GetProperty("reason").GetString();

    protected static List<JsonElement> ItemsOf(ApiResponse query) => [.. query.Body.GetProperty("items").EnumerateArray()];

    /// <summary>One text property of every row of a paged list.</summary>
    protected static List<string?> TextsOf(ApiResponse query, string property) => ItemsOf(query).ConvertAll(row => row.GetProperty(property).GetString());

    /// <summary>Runs an action and returns its result. Fails the test when the action fails.</summary>
    protected async Task<JsonElement> Do(string action, object input)
    {
        var (_, e) = await PreviewAndExecute(action, input);
        e.ShouldSucceed();
        return ResultOf(e);
    }

    protected async Task<Guid> CreateBuilding(string name = "Mill House")
        => (await Do("create_building", new { name, address = "1 Mill Lane, Leeds" })).GetProperty("id").GetGuid();

    /// <summary>A new user with the officer role, responsible for these buildings.</summary>
    protected async Task<Guid> CreateOfficer(string name, params Guid[] buildingIds)
    {
        var userId = Factory.CreateUser(name, Role.Officer);
        foreach (var buildingId in buildingIds)
        {
            await Do("add_building_officer", new { buildingId, userId });
        }

        return userId;
    }

    protected Guid CreateTenant(string name) => Factory.CreateUser(name, Role.Tenant);

    /// <summary>An officer of no building, who sees this home only because they live in it.</summary>
    protected async Task<Guid> CreateOfficerWhoLivesIn(Guid homeId, string name = "priya")
    {
        var userId = Factory.CreateUser(name, Role.Officer, Role.Tenant);
        await MoveIn(homeId, userId);
        return userId;
    }

    protected async Task<Guid> AddHome(Guid buildingId, string label = "Flat 1")
        => (await Do("add_home", new { buildingId, label })).GetProperty("id").GetGuid();

    protected Task MoveIn(Guid homeId, Guid tenantId, string from = Today) => Do("move_in_tenant", new { homeId, tenantId, from });

    protected Task MoveOut(Guid homeId, Guid tenantId, string to = Today) => Do("move_out_tenant", new { homeId, tenantId, to });

    protected async Task<Guid> CreateContractor(string name = "Dampco Ltd") => (await Do("create_contractor", new { name })).GetProperty("id").GetGuid();

    /// <summary>A new user with the contractor role, who signs in for this firm.</summary>
    protected async Task<Guid> CreateContractorUser(string name, Guid contractorId)
    {
        var userId = Factory.CreateUser(name, Role.Contractor);
        await Do("add_contractor_user", new { contractorId, userId });
        return userId;
    }

    /// <returns>The id of the certificate.</returns>
    protected async Task<Guid> AddCertificate(Guid contractorId, string kind = "gas_registration", string validUntil = "2026-12-31")
    {
        var reference = Guid.NewGuid().ToString("N");
        var contractor = await Do("add_certificate", new { contractorId, kind, reference, validUntil });
        return contractor.GetProperty("certificates").EnumerateArray().Single(c => c.GetProperty("reference").GetString() == reference).GetProperty("id").GetGuid();
    }

    protected Task ArchiveBuilding(Guid buildingId) => Do("archive_building", new { buildingId });
}
