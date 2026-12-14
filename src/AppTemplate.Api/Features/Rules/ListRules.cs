using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common.Rules;
using OneOf;

namespace AppTemplate.Api.Features.Rules;

/// <param name="Search">Only rules whose id, statement, owner or source contains this text, ignoring case.</param>
/// <param name="Action">Only rules that guard this action, e.g. <c>archive_project</c>.</param>
public sealed record ListRulesInput(string? Search = null, string? Action = null);

/// <param name="ValidTo">When the rule stops applying; null while no end is decided.</param>
/// <param name="InForce">Whether the rule applies now.</param>
/// <param name="Actions">The actions the rule guards.</param>
/// <param name="Refusals">How often the rule refused an action in the last 30 days, per action and channel.</param>
/// <param name="Overrides">How many times a caller overrode the rule in the last 30 days; always 0 for a hard rule.</param>
public sealed record RuleDto(
    string Id,
    RuleStrength Strength,
    string Statement,
    string Owner,
    DateTimeOffset ValidFrom,
    DateTimeOffset? ValidTo,
    bool InForce,
    IReadOnlyList<RuleSource> Sources,
    IReadOnlyList<string> Actions,
    IReadOnlyList<RuleRefusalDto> Refusals,
    int Overrides);

/// <param name="Channel"><c>http</c>, <c>mcp</c> or <c>in_process</c>.</param>
public sealed record RuleRefusalDto(string Action, string Channel, int Count);

[Query(
    "list_rules",
    "List the business rules that guard this app's actions, with the sources each rule comes from. A hard rule blocks and nobody can override it; a soft rule can be overridden with acknowledgedRules and a reason. Read each source's type, weight and establishes before citing it: an internal decision is not law. Optional search matches id, statement, owner and source; action keeps the rules of one action. refusals and overrides count the last 30 days; trying again counts again, so they are attempts, not cases.")]
public sealed class ListRules(ActionRegistry registry, RuleCountStore store) : IQuery<ListRulesInput, IReadOnlyList<RuleDto>>
{
    /// <summary>UTC days the counts cover, today included.</summary>
    private const int CountedDays = 30;

    public async Task<OneOf<IReadOnlyList<RuleDto>>> Run(ListRulesInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        var counts = await store.SinceAsync(DateOnly.FromDateTime(now.UtcDateTime).AddDays(1 - CountedDays), ctx.CancellationToken);
        IReadOnlyList<RuleDto> rules =
        [
            .. registry.All
                .SelectMany(a => a.Rules.Select(rule => (Rule: rule, Action: a.Name)))
                .GroupBy(x => x.Rule, x => x.Action)
                .Where(g => input.Action is null || g.Contains(input.Action, StringComparer.Ordinal))
                .Where(g => string.IsNullOrWhiteSpace(input.Search) || Matches(g.Key, input.Search.Trim()))
                .OrderBy(g => g.Key.Id, StringComparer.Ordinal)
                .Select(g => new RuleDto(
                    g.Key.Id, g.Key.Strength, g.Key.Statement, g.Key.Owner, g.Key.ValidFrom, g.Key.ValidTo, g.Key.IsInForce(now),
                    g.Key.Sources, [.. g],
                    [.. counts.Refusals[g.Key.Id].Select(r => new RuleRefusalDto(r.Action, r.Channel, r.Count))],
                    counts.Overrides.GetValueOrDefault(g.Key.Id))),
        ];
        return OneOf<IReadOnlyList<RuleDto>>.FromT0(rules);
    }

    private static bool Matches(BusinessRule rule, string search)
        => rule.Sources.Select(s => s.Reference).Concat(rule.Sources.Select(s => s.Establishes))
            .Append(rule.Id).Append(rule.Statement).Append(rule.Owner)
            .Any(text => text.Contains(search, StringComparison.OrdinalIgnoreCase));
}
