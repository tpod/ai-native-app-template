namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>Change feed and stream settings, bound to the <c>LiveUpdates</c> configuration section.</summary>
public sealed class LiveUpdateOptions
{
    public const string Section = "LiveUpdates";

    /// <summary>False keeps the background worker idle; tests poll themselves.</summary>
    public bool WorkerEnabled { get; set; } = true;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// How long a row may become visible after one with a higher id and still be delivered. A transaction that takes
    /// longer to commit is missed.
    /// </summary>
    public TimeSpan LateCommitWindow { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>A browser that missed more rows than this starts over instead of catching up.</summary>
    public int MaxReplayRows { get; set; } = 5000;

    /// <summary>A stream ends after about this time, and the browser's new connection is authenticated again.</summary>
    public TimeSpan MaxStreamLifetime { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(20);
}
