namespace AppTemplate.Api.Data;

/// <summary>Where a planned run is.</summary>
public enum RunState
{
    /// <summary>Waits for its time, or for its next attempt.</summary>
    Planned,

    /// <summary>Its record is paused. It starts nowhere until somebody resumes the record.</summary>
    Paused,

    /// <summary>Its action ran.</summary>
    Done,

    /// <summary>Somebody, or another action, called it off.</summary>
    Cancelled,

    /// <summary>It could not run and waits for a person.</summary>
    NeedsAttention,
}
