using System.Globalization;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;

namespace AppTemplate.Domain.Homes;

[Error("home.not_found", ErrorKind.NotFound, "Home not found")]
public sealed record HomeNotFound(HomeId HomeId) : AppError
{
    public override string Message => $"Home {HomeId.Value} does not exist.";
    public override string Suggestion => "Find the building with list_buildings, then its homes with list_homes.";
    public override object? Details => new { homeId = HomeId.Value };
}

[Error("home.label_taken", ErrorKind.Conflict, "Label already taken")]
public sealed record HomeLabelTaken(string Label, HomeId ExistingHomeId) : AppError
{
    public override string Message => $"The building already has a home '{Label}'.";
    public override string Suggestion => "Choose a different label; list_homes with the buildingId shows those in use.";
    public override object? Details => new { label = Label, existingHomeId = ExistingHomeId.Value };
}

[Error("home.already_tenant", ErrorKind.Conflict, "Already lives here")]
public sealed record HomeAlreadyTenant(HomeId HomeId, UserId TenantId) : AppError
{
    public override string Message => $"User {TenantId.Value} already lives in home {HomeId.Value}.";
    public override string Suggestion => "No action needed; get_home shows who lives there and since when.";
    public override object? Details => new { homeId = HomeId.Value, tenantId = TenantId.Value };
}

[Error("home.not_a_tenant", ErrorKind.Conflict, "Does not live here")]
public sealed record HomeNotATenant(HomeId HomeId, UserId TenantId) : AppError
{
    public override string Message => $"User {TenantId.Value} does not live in home {HomeId.Value}.";
    public override string Suggestion => "Use the tenantId of a tenancy without an end from get_home.";
    public override object? Details => new { homeId = HomeId.Value, tenantId = TenantId.Value };
}

[Error("home.date_in_future", ErrorKind.Conflict, "Date is in the future")]
public sealed record HomeDateInFuture(DateOnly Date, DateOnly Today) : AppError
{
    public override string Message => $"{Text(Date)} is after today, {Text(Today)}. A move is recorded once it has happened.";
    public override string Suggestion => $"Use {Text(Today)} or an earlier day.";
    public override object? Details => new { date = Date, today = Today };

    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

[Error("home.ends_before_start", ErrorKind.Conflict, "Ends before it starts")]
public sealed record HomeEndsBeforeStart(DateOnly From, DateOnly To) : AppError
{
    public override string Message
        => string.Create(CultureInfo.InvariantCulture, $"The tenant moved in on {From:yyyy-MM-dd}, so they cannot have moved out on {To:yyyy-MM-dd}.");

    public override string Suggestion => string.Create(CultureInfo.InvariantCulture, $"Use {From:yyyy-MM-dd} or a later day.");
    public override object? Details => new { from = From, to = To };
}
