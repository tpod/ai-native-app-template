using System.Diagnostics;

namespace AppTemplate.Api.Actions.Telemetry;

/// <summary>Names and the <see cref="ActivitySource"/> for action spans and metrics (spec §7.8).</summary>
public static class ActionTelemetry
{
    /// <summary>Source and meter name. ServiceDefaults repeats this string because it cannot reference the Api.</summary>
    public const string Name = "AppTemplate.Actions";

    public static readonly ActivitySource Source = new(Name);

    public const string TagName = "action.name";
    public const string TagPhase = "action.phase";
    public const string TagOutcome = "action.outcome";
    public const string TagAggregateType = "aggregate.type";
    public const string TagAggregateId = "aggregate.id";
    public const string TagStaleReason = "preview.stale_reason";

    /// <summary>The ids of the business rules that stopped the call (blocked, or not acknowledged), comma-separated.</summary>
    public const string TagRuleId = "rule.id";

    /// <summary>The app's id of the calling user. Spans only: it has too many values for a metric.</summary>
    public const string TagUserId = "user.id";

    /// <summary>The connection of the agent that calls for the user. Spans only, like <see cref="TagUserId"/>.</summary>
    public const string TagAgentId = "agent.id";

    public const string OutcomeSuccess = "success";
    public const string OutcomeUnexpected = "internal.unexpected";
}
