using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class AddBuildingOfficerTests : HousingTestBase
{
    [Fact]
    [Covers("add_building_officer", Case.HappyPath)]
    public async Task PreviewAndExecute_Officer_IsListedByName()
    {
        var buildingId = await CreateBuilding();
        var userId = await CreateOfficer("priya");

        var (p, e) = await PreviewAndExecute("add_building_officer", new { buildingId, userId });

        p.Body.GetProperty("summary").GetString().ShouldBe("Make 'priya' an officer of 'Mill House'.");
        e.ShouldSucceed();
        var officer = (await Query("get_building", new { buildingId })).Body.GetProperty("officers").EnumerateArray().ShouldHaveSingleItem();
        officer.GetProperty("id").GetGuid().ShouldBe(userId);
        officer.GetProperty("name").GetString().ShouldBe("priya");
    }

    [Fact]
    public async Task Preview_AlreadyOfficer_WarnsAndChangesNothing()
    {
        var buildingId = await CreateBuilding();
        var userId = await CreateOfficer("priya", buildingId);

        var p = await Preview("add_building_officer", new { buildingId, userId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("building.unchanged");
    }

    [Fact]
    [Covers("add_building_officer", "user.role_missing")]
    public async Task Preview_UserWithoutTheRole_ReturnsRoleMissing()
    {
        var p = await Preview("add_building_officer", new { buildingId = await CreateBuilding(), userId = CreateTenant("tom") });

        p.ShouldFailWith("user.role_missing", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("role").GetString().ShouldBe("officer");
    }

    [Fact]
    [Covers("add_building_officer", "building.not_found")]
    public async Task Preview_UnknownBuilding_ReturnsNotFound()
        => (await Preview("add_building_officer", new { buildingId = Guid.NewGuid(), userId = Factory.AdminId }))
            .ShouldFailWith("building.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("add_building_officer", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("add_building_officer", new { buildingId = await CreateBuilding(), userId = Guid.NewGuid() }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("add_building_officer", "building.archived")]
    public async Task Preview_ArchivedBuilding_ReturnsArchived()
    {
        var buildingId = await CreateBuilding();
        await ArchiveBuilding(buildingId);

        (await Preview("add_building_officer", new { buildingId, userId = await CreateOfficer("priya") }))
            .ShouldFailWith("building.archived", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("add_building_officer", "validation.failed")]
    public async Task Preview_EmptyUserId_ReturnsNotEmpty()
        => (await Preview("add_building_officer", new { buildingId = Guid.NewGuid(), userId = Guid.Empty }))
            .ShouldHaveFieldError("userId", "user_id.not_empty");

    [Fact]
    [Covers("add_building_officer", Case.Stale)]
    public async Task Execute_RoleRevokedSincePreview_ReturnsStale()
    {
        var input = new { buildingId = await CreateBuilding(), userId = Factory.CreateUser("priya", Role.Officer) };
        var p = await Preview("add_building_officer", input);
        await Do("revoke_role", new { input.userId, role = "officer" });

        var e = await Execute("add_building_officer", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }
}
