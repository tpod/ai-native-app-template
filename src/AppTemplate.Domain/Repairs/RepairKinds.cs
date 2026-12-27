namespace AppTemplate.Domain.Repairs;

public enum RepairCategory
{
    Gas,
    DampAndMould,
    Heating,
    Electrical,
    Plumbing,
    Other,
}

public enum RepairStatus
{
    Reported,
    Assessed,
    WorkDone,
    Closed,
    Cancelled,
}

/// <summary>What an officer makes of the report.</summary>
public enum RepairUrgency
{
    /// <summary>A danger that must be made safe within hours.</summary>
    Emergency,

    /// <summary>It may harm someone's health or safety, so it must be investigated first.</summary>
    PossibleHazard,
    Routine,
}

public enum InvestigationOutcome
{
    NoHazard,

    /// <summary>A significant risk of harm.</summary>
    SignificantHazard,

    /// <summary>A significant and imminent risk of harm.</summary>
    EmergencyHazard,
}

/// <summary>What must have happened by the deadline of a repair.</summary>
public enum RepairDueFor
{
    Investigate,
    MakeSafe,
    Repair,
}
