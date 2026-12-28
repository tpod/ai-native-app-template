namespace AppTemplate.Domain.Common.Scheduling;

/// <summary>What a pause of the record does to the date of a planned run. Each run says it; there is no default.</summary>
public enum OnPause
{
    /// <summary>The waiting time that was left starts again when the record resumes.</summary>
    MoveDate,

    /// <summary>The date stays. When it has passed at the resume, the run is due at once.</summary>
    KeepDate,
}
