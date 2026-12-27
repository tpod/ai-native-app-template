using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Homes;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>The unique indexes that keep two requests at the same moment from taking one name: they ignore case, and the one on buildings skips archived ones.</summary>
public sealed class HousingNamesTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    [Fact]
    public async Task Save_SecondActiveBuildingWithTheName_IsRefused()
    {
        await using var db = NewContext();
        db.AddRange(NewBuilding("Mill House"), NewBuilding("MILL HOUSE"));

        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Save_NameOfAnArchivedBuilding_IsStored()
    {
        await using var db = NewContext();
        var archived = NewBuilding("Mill House");
        archived.Archive(homesWithTenants: 0, openRepairs: 0).IsT0.ShouldBeTrue();
        db.AddRange(archived, NewBuilding("mill house"));

        (await db.SaveChangesAsync(Ct)).ShouldBe(2);
    }

    [Fact]
    public async Task Save_SecondHomeWithTheLabel_IsRefused()
    {
        await using var db = NewContext();
        var building = NewBuilding("Mill House");
        db.AddRange(building, NewHome(building, "Flat 1"), NewHome(building, "FLAT 1"));

        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Save_SecondContractorWithTheName_IsRefused()
    {
        await using var db = NewContext();
        db.AddRange(NewContractor("Dampco Ltd"), NewContractor("dampco LTD"));

        await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    private static Contractor NewContractor(string name)
        => Contractor.Create(ContractorId.From(Guid.CreateVersion7()), ContractorName.Create(name).AsT0, null).AsT0;

    private static Building NewBuilding(string name)
        => Building.Create(BuildingId.From(Guid.CreateVersion7()), BuildingName.Create(name).AsT0, BuildingAddress.Create("1 Mill Lane").AsT0, null).AsT0;

    private static Home NewHome(Building building, string label)
        => Home.Add(HomeId.From(Guid.CreateVersion7()), building, HomeLabel.Create(label).AsT0, null).AsT0;
}
