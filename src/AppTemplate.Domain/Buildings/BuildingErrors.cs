using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Buildings;

[Error("building.not_found", ErrorKind.NotFound, "Building not found")]
public sealed record BuildingNotFound(BuildingId BuildingId) : AppError
{
    public override string Message => $"Building {BuildingId.Value} does not exist.";
    public override string Suggestion => "Search list_buildings for the building's name to find its id.";
    public override object? Details => new { buildingId = BuildingId.Value };
}

[Error("building.name_taken", ErrorKind.Conflict, "Building name already taken")]
public sealed record BuildingNameTaken(string Name, BuildingId ExistingBuildingId) : AppError
{
    public override string Message => $"An active building named '{Name}' already exists.";
    public override string Suggestion => "Choose a different name; search list_buildings for the name to see which exist.";
    public override object? Details => new { name = Name, existingBuildingId = ExistingBuildingId.Value };
}

[Error("building.archived", ErrorKind.Conflict, "Building is archived")]
public sealed record BuildingIsArchived(BuildingId BuildingId) : AppError
{
    public override string Message => $"Building {BuildingId.Value} is archived, so nothing can be added to it or changed.";
    public override string Suggestion => "Use another building; list_buildings with status [\"active\"] shows them.";
    public override object? Details => new { buildingId = BuildingId.Value };
}

[Error("building.in_use", ErrorKind.Conflict, "Building is in use")]
public sealed record BuildingInUse(BuildingId BuildingId, int HomesWithTenants) : AppError
{
    public override string Message => $"{HomesWithTenants} home(s) in building {BuildingId.Value} have a tenant, so it cannot be archived.";
    public override string Suggestion => "Move the tenants out first with move_out_tenant; list_homes with this buildingId shows who lives there.";
    public override object? Details => new { buildingId = BuildingId.Value, homesWithTenants = HomesWithTenants };
}
