using System.Text.RegularExpressions;
using AppTemplate.Api.Data;

namespace AppTemplate.Api.Actions;

/// <summary>
/// What set a change off, stored on each history row. The framework records <c>request</c> (an HTTP or MCP call),
/// <c>event</c> (an event handler run by the outbox) and <c>schedule</c> (a run planned earlier) itself. Other
/// in-process code states its cause with <see cref="Job"/> or <see cref="External"/>. A cause never changes what a
/// call may do.
/// </summary>
public sealed partial record Cause
{
    public const string KindRequest = "request";
    public const string KindEvent = "event";
    public const string KindSchedule = "schedule";
    public const string KindJob = "job";
    public const string KindExternal = "external";

    /// <summary>Seen by the framework itself.</summary>
    public const string BasisRecorded = "recorded";

    /// <summary>Said by the app's own code.</summary>
    public const string BasisStated = "stated";

    private Cause(string kind, string? name, string? reference, long? causationId)
    {
        Kind = kind;
        Name = name;
        Reference = reference;
        CausationId = causationId;
    }

    /// <summary><see cref="KindRequest"/>, <see cref="KindEvent"/>, <see cref="KindSchedule"/>, <see cref="KindJob"/> or <see cref="KindExternal"/>.</summary>
    public string Kind { get; }

    /// <summary>For an event the subscriber key, for a planned run its purpose, for a job its name, for an outside message the source.</summary>
    public string? Name { get; }

    /// <summary>For a planned run its id, for an outside message the sender's own reference, for a job an optional run id.</summary>
    public string? Reference { get; }

    /// <summary>The history row that directly led to this change; set only for an event and a planned run.</summary>
    internal long? CausationId { get; }

    /// <summary>The date a run was planned for; set only for a planned run.</summary>
    internal DateTimeOffset? DueAt { get; private init; }

    /// <summary><see cref="BasisRecorded"/> for a request, an event or a planned run, <see cref="BasisStated"/> otherwise.</summary>
    public string Basis => BasisOf(Kind);

    /// <summary>An HTTP or MCP call: a person or an agent decided it.</summary>
    internal static Cause Request { get; } = new(KindRequest, null, null, null);

    /// <summary>A scheduled or background job of the app, such as a nightly import.</summary>
    /// <param name="name">A stable name, matching <c>^[a-z0-9-]+$</c>, e.g. <c>nightly-import</c>.</param>
    /// <param name="runId">Which run of the job, when it has one. Trimmed and cut to 200 characters.</param>
    public static Cause Job(string name, string? runId = null) => new(KindJob, CheckName(name), Cut(runId), null);

    /// <summary>A message from outside the app, such as an email or a file.</summary>
    /// <param name="source">A stable name for where it came from, matching <c>^[a-z0-9-]+$</c>, e.g. <c>mail-import</c>.</param>
    /// <param name="reference">The sender's own reference. It comes from outside: trimmed and cut to 200 characters; keep personal data out of it.</param>
    public static Cause External(string source, string? reference = null) => new(KindExternal, CheckName(source), Cut(reference), null);

    /// <summary>An event delivered by the outbox to <paramref name="subscriber"/>; <paramref name="historyId"/> is its history row.</summary>
    internal static Cause Event(string subscriber, long historyId) => new(KindEvent, subscriber, null, historyId);

    /// <summary>A run that an earlier change planned; <paramref name="plannedByHistoryId"/> is the history row of that change.</summary>
    internal static Cause Schedule(string purpose, Guid runId, long plannedByHistoryId, DateTimeOffset dueAt)
        => new(KindSchedule, purpose, runId.ToString("D"), plannedByHistoryId) { DueAt = dueAt };

    /// <summary>The basis of a stored kind: whether the framework saw it or the app's code said it.</summary>
    public static string BasisOf(string kind) => kind is KindRequest or KindEvent or KindSchedule ? BasisRecorded : BasisStated;

    private static string CheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!NamePattern().IsMatch(name) || name.Length > HistoryEntry.CauseTextMaxLength)
        {
            throw new ArgumentException($"A cause name must match ^[a-z0-9-]+$ and be at most {HistoryEntry.CauseTextMaxLength} characters, e.g. \"nightly-import\". Got \"{name}\".", nameof(name));
        }

        return name;
    }

    private static string? Cut(string? text)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed[..Math.Min(trimmed.Length, HistoryEntry.CauseTextMaxLength)];
    }

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex NamePattern();
}
