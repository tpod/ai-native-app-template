namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>Says that an aggregate changed, not how: the browser asks for the data, and access is checked there.</summary>
public sealed record ChangeHint(string Type, string Id, int Version);

public enum ResetKind
{
    None,

    /// <summary>Changes were missed: everything the browser holds may be old.</summary>
    Keep,

    /// <summary>The user's access changed: the browser must also drop what is not on screen.</summary>
    Clear,
}

/// <summary>What a stream sends next. No changes and <see cref="ResetKind.None"/> is a heartbeat.</summary>
/// <param name="Position">Where to resume after this batch. It trails the newest row, so resuming repeats hints but skips none.</param>
public sealed record ChangeBatch(IReadOnlyList<ChangeHint> Changes, ResetKind Reset, long Position);
