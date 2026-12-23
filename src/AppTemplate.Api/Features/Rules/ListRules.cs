using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using OneOf;

namespace AppTemplate.Api.Features.Rules;

/// <param name="Search">Only rules whose id, statement, owner or source contains this text, ignoring case.</param>
/// <param name="Action">Only rules that guard this action, e.g. <c>archive_project</c>.</param>
public sealed record ListRulesInput(string? Search = null, string? Action = null);

/// <param name="Statement">The rule in plain language, with the standard value in force now of each setting it names.</param>
/// <param name="ValidTo">When the rule stops applying; null while no end is decided.</param>
/// <param name="InForce">Whether the rule applies now.</param>
/// <param name="Actions">The actions the rule guards.</param>
/// <param name="Settings">The runtime settings that hold the rule's numbers, with the values in the statement.</param>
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
    IReadOnlyList<RuleSettingDto> Settings);

/// <summary>A setting a rule reads, and the value shown in its statement.</summary>
/// <param name="StartsAt">When the value started; null for a declared default that is not stored yet.</param>
public sealed record RuleSettingDto(string Name, string Value, string Unit, string Level, DateTimeOffset? StartsAt)
{
    public static RuleSettingDto From(ISettingValue value) => new(value.Name, value.Text, value.Unit, value.Level, value.StartsAt);
}

[Query(
    "list_rules",
    "List the business rules that guard this app's actions, with the sources each rule comes from. A hard rule blocks and nobody can override it; a soft rule can be overridden with acknowledgedRules and a reason. Read each source's type, weight and establishes before citing it: an internal decision is not law. Optional search matches id, statement, owner and source; action keeps the rules of one action.",
    Permission = "rules.read")]
public sealed class ListRules(ActionRegistry registry) : IQuery<ListRulesInput, IReadOnlyList<RuleDto>>
{
    public async Task<OneOf<IReadOnlyList<RuleDto>>> Run(ListRulesInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        var groups = registry.All
            .SelectMany(a => a.Rules.Select(rule => (Rule: rule, Action: a.Name)))
            .GroupBy(x => x.Rule, x => x.Action)
            .Where(g => input.Action is null || g.Contains(input.Action, StringComparer.Ordinal))
            .Where(g => string.IsNullOrWhiteSpace(input.Search) || Matches(g.Key, input.Search.Trim()))
            .OrderBy(g => g.Key.Id, StringComparer.Ordinal)
            .ToList();

        List<RuleDto> rules = [];
        foreach (var g in groups)
        {
            var values = await StandardValues(g.Key, ctx);
            rules.Add(new RuleDto(
                g.Key.Id, g.Key.Strength, RuleText.Render(g.Key, values), g.Key.Owner, g.Key.ValidFrom, g.Key.ValidTo, g.Key.IsInForce(now),
                g.Key.Sources, [.. g], [.. values.Select(RuleSettingDto.From)]));
        }

        return OneOf<IReadOnlyList<RuleDto>>.FromT0(rules);
    }

    /// <summary>The standard value in force now of each setting the rule reads.</summary>
    internal static async Task<IReadOnlyList<ISettingValue>> StandardValues(BusinessRule rule, ActionContext ctx)
    {
        List<ISettingValue> values = [];
        foreach (var setting in rule.Settings)
        {
            values.Add(await ctx.Settings.GetAny(setting));
        }

        return values;
    }

    private static bool Matches(BusinessRule rule, string search)
        => rule.Sources.Select(s => s.Reference).Concat(rule.Sources.Select(s => s.Establishes))
            .Append(rule.Id).Append(rule.Statement).Append(rule.Owner)
            .Any(text => text.Contains(search, StringComparison.OrdinalIgnoreCase));
}
