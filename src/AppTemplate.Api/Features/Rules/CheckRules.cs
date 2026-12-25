using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Common.Rules;
using OneOf;

namespace AppTemplate.Api.Features.Rules;

/// <param name="AggregateType">The aggregate's type name, e.g. <c>Project</c>. Case-insensitive.</param>
/// <param name="AggregateId">The aggregate's id.</param>
public sealed record CheckRulesInput(string AggregateType, Guid AggregateId);

public enum RuleState
{
    Broken,
    Ok,
    NotInForce,

    /// <summary>The rule needs the action's input, so only a preview can tell.</summary>
    DependsOnInput,
}

/// <param name="Message">What is wrong now; null unless the rule is broken.</param>
/// <param name="RetryAfter">When the rule is no longer broken, if known.</param>
public sealed record RuleStateDto(
    string Id,
    RuleStrength Strength,
    string Statement,
    RuleState State,
    string? Message,
    string? Suggestion,
    DateTimeOffset? RetryAfter,
    IReadOnlyList<RuleSource> Sources);

public sealed record ActionRulesDto(string Action, IReadOnlyList<RuleStateDto> Rules);

/// <param name="Actions">Every action about this aggregate that a business rule guards.</param>
public sealed record CheckRulesResult(DateTimeOffset CheckedAt, IReadOnlyList<ActionRulesDto> Actions);

[Query(
    "check_rules",
    "Which business rules stand in the way for one aggregate right now, per action, before you try the action. state is broken, ok, not_in_force or depends_on_input (only a preview can tell). A broken hard rule blocks; a broken soft rule needs acknowledgedRules and a reason. This covers business rules only: an action without a broken rule can still fail for another reason, so preview stays the authority.",
    Permission = "rules.read")]
public sealed class CheckRules(ActionRegistry registry, IServiceProvider services) : IQuery<CheckRulesInput, CheckRulesResult>
{
    public async Task<OneOf<CheckRulesResult, UnknownAggregateType, AuthForbidden, AuthRecordForbidden, RuleSubjectNotFound>> Run(CheckRulesInput input, ActionContext ctx)
    {
        if (!AggregateTypes.FindReadable(ctx, input.AggregateType).TryPickT0(out var type, out var error))
        {
            return error.Match<OneOf<CheckRulesResult, UnknownAggregateType, AuthForbidden, AuthRecordForbidden, RuleSubjectNotFound>>(unknown => unknown, forbidden => forbidden);
        }

        if (await AggregateTypes.FindForbidden(ctx, type, input.AggregateId.ToString("D")) is { } recordForbidden)
        {
            return recordForbidden;
        }

        List<ActionRulesDto> actions = [];
        foreach (var action in registry.All.Where(a => a.Rules.Count > 0 && a.RuleSubject == type))
        {
            IReadOnlyList<RuleFinding> findings = [];
            if (action.CheckNowAsync is { } checkNow)
            {
                var handler = ActivatorUtilities.GetServiceOrCreateInstance(services, action.HandlerType);
                if (await checkNow(handler, input.AggregateId, ctx) is not { } check)
                {
                    return new RuleSubjectNotFound(type.Name, input.AggregateId);
                }

                findings = check.Findings;
            }

            List<RuleStateDto> states = [];
            foreach (var rule in action.Rules)
            {
                var finding = findings.FirstOrDefault(f => f.Rule == rule);

                // A rule the check did not evaluate shows the standard values in force now.
                var statement = finding?.Statement ?? RuleText.Render(rule, await ListRules.StandardValues(rule, ctx));
                states.Add(StateOf(rule, finding, statement));
            }

            actions.Add(new(action.Name, states));
        }

        return new CheckRulesResult(ctx.Time.GetUtcNow(), actions);
    }

    private static RuleStateDto StateOf(BusinessRule rule, RuleFinding? finding, string statement)
    {
        var state = finding?.Outcome switch
        {
            RuleOutcome.Broken => RuleState.Broken,
            RuleOutcome.Ok => RuleState.Ok,
            RuleOutcome.NotInForce => RuleState.NotInForce,
            _ => RuleState.DependsOnInput,
        };
        var broken = state == RuleState.Broken ? finding : null;
        return new(rule.Id, rule.Strength, statement, state, broken?.Message, broken?.Suggestion, broken?.RetryAfter, rule.Sources);
    }
}
