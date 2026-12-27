using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Common.Rules;

/// <summary>
/// A rule someone outside the code decided, with the source it comes from. Declared once as a <c>static readonly</c>
/// field next to its aggregate, for example <c>ProjectRules.ArchiveNeedsTasksDone</c>.
/// </summary>
/// <remarks>
/// An ordinary failure, such as a missing id or a finished state, is an <see cref="AppError"/> and not a rule: nobody
/// could be named as its source.
/// </remarks>
public abstract class BusinessRule
{
    /// <summary>Stable identifier, e.g. <c>project.archive_needs_tasks_done</c>. Never rename it: clients and stored rows use it.</summary>
    public required string Id { get; init; }

    /// <summary>The rule in plain language, as a person reads it.</summary>
    public required string Statement { get; init; }

    /// <summary>The role or team that answers questions about the rule.</summary>
    public required string Owner { get; init; }

    /// <summary>What the rule is about, to filter the catalogue. It never decides access.</summary>
    public required Topic Topic { get; init; }

    /// <summary>Where the rule comes from. At least one source must be <see cref="SourceWeight.Binding"/>.</summary>
    public required IReadOnlyList<RuleSource> Sources { get; init; }

    /// <summary>The rule applies from this moment.</summary>
    public required DateTimeOffset ValidFrom { get; init; }

    /// <summary>The rule no longer applies from this moment; null while no end is decided.</summary>
    public DateTimeOffset? ValidTo { get; init; }

    /// <summary>
    /// The settings that hold the rule's numbers. <see cref="Statement"/> names each one as <c>{setting.name}</c>, or
    /// <c>{setting.name:unit}</c> to add its unit, and shows the value in force wherever the rule is shown.
    /// </summary>
    public IReadOnlyList<ISetting> Settings { get; init; } = [];

    public abstract RuleStrength Strength { get; }

    public bool IsInForce(DateTimeOffset now) => now >= ValidFrom && (ValidTo is not { } end || now < end);

    /// <summary>Evaluates the rule once. Outside its validity period it is <see cref="RuleOutcome.NotInForce"/>, whatever <paramref name="broken"/> says.</summary>
    /// <param name="broken">True when the rule is broken in the current situation.</param>
    /// <param name="message">What is wrong now, with its facts. Write times as absolute: the preview token binds this text.</param>
    /// <param name="suggestion">The next step the caller can take.</param>
    /// <param name="retryAfter">When the same call would no longer break the rule, if that is known.</param>
    /// <param name="settings">The values of <see cref="Settings"/> the evaluation used; one for each, or the call fails.</param>
    public RuleFinding When(
        DateTimeOffset now, bool broken, string message, string suggestion, DateTimeOffset? retryAfter = null, IReadOnlyList<ISettingValue>? settings = null)
        => new(this, !IsInForce(now) ? RuleOutcome.NotInForce : broken ? RuleOutcome.Broken : RuleOutcome.Ok, message, suggestion, retryAfter, settings ?? []);
}
