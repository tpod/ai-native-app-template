namespace AppTemplate.Api.Data;

/// <summary>
/// Which outbox rows a claim takes. Each lane is drained by its own loop, so a webhook receiver that hangs never
/// holds up local handlers and publishers.
/// </summary>
public enum OutboxLane
{
    /// <summary>In-process handlers and publishers, delivered one at a time.</summary>
    Local,

    /// <summary>Webhooks, delivered concurrently: their latency belongs to third parties.</summary>
    Webhooks,
}
