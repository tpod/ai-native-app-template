namespace AppTemplate.Api.Data;

/// <summary>
/// One soft rule a caller overrode in one execute, stored append-only in the same transaction as the change. The reason,
/// channel and client are on the <see cref="HistoryEntry"/> rows with the same <see cref="ExecutionId"/>. The texts are
/// copied, so the decision can still be explained after the rule changes in code.
/// </summary>
public sealed class RuleOverride
{
    public const int RuleIdMaxLength = 200;

    // EF only.
    private RuleOverride()
    {
        RuleId = null!;
        Statement = null!;
        Message = null!;
    }

    public RuleOverride(Guid executionId, string ruleId, string statement, string message, DateTimeOffset occurredAt)
    {
        ExecutionId = executionId;
        RuleId = ruleId;
        Statement = statement;
        Message = message;
        OccurredAt = occurredAt;
    }

    public long Id { get; init; }

    public Guid ExecutionId { get; init; }

    public string RuleId { get; init; }

    /// <summary>The rule as it read when it was overridden.</summary>
    public string Statement { get; init; }

    /// <summary>What the preview said was wrong.</summary>
    public string Message { get; init; }

    public DateTimeOffset OccurredAt { get; init; }
}
