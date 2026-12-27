using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using OneOf;

namespace AppTemplate.Api.Features.Rules;

/// <param name="Search">Only rules whose id, statement, owner or source contains this text, ignoring case.</param>
/// <param name="Action">Only rules that guard this action, e.g. <c>archive_project</c>.</param>
/// <param name="Topic">Only rules of this topic, by its id, e.g. <c>users</c>.</param>
/// <param name="Strength">Only rules that block (hard) or only those that warn (soft).</param>
/// <param name="SourceType">Only rules with a binding source of this type. A law that is only background does not count.</param>
/// <param name="ConcernsMe">true: only rules that guard an action you may use. false: only the others.</param>
public sealed record ListRulesInput(
    string? Search = null,
    string? Action = null,
    string? Topic = null,
    RuleStrength? Strength = null,
    SourceType? SourceType = null,
    bool? ConcernsMe = null);

/// <param name="Statement">The rule in plain language, with the standard value in force now of each setting it names.</param>
/// <param name="ValidTo">When the rule stops applying; null while no end is decided.</param>
/// <param name="InForce">Whether the rule applies now.</param>
/// <param name="Actions">The actions the rule guards.</param>
/// <param name="Settings">The runtime settings that hold the rule's numbers, with the values in the statement.</param>
/// <param name="ConcernsMe">Whether the rule guards an action the caller may use.</param>
public sealed record RuleDto(
    string Id,
    RuleStrength Strength,
    string Statement,
    string Owner,
    TopicDto Topic,
    DateTimeOffset ValidFrom,
    DateTimeOffset? ValidTo,
    bool InForce,
    IReadOnlyList<RuleSource> Sources,
    IReadOnlyList<string> Actions,
    IReadOnlyList<RuleSettingDto> Settings,
    bool ConcernsMe);

/// <summary>A setting a rule reads, and the value shown in its statement.</summary>
/// <param name="StartsAt">When the value started; null for a declared default that is not stored yet.</param>
public sealed record RuleSettingDto(string Name, string Value, string Unit, string Level, DateTimeOffset? StartsAt)
{
    public static RuleSettingDto From(ISettingValue value) => new(value.Name, value.Text, value.Unit, value.Level, value.StartsAt);
}

[Query(
    "list_rules",
    "List the business rules that guard this app's actions, with the sources each rule comes from. A hard rule blocks and nobody can override it; a soft rule can be overridden with acknowledgedRules and a reason. Read each source's type, weight and establishes before citing it: an internal decision is not law. Optional search matches id, statement, owner and source; action keeps the rules of one action; topic, strength, sourceType (binding sources only) and concernsMe (rules that guard an action you may use) narrow the list.",
    Permission = "rules.read")]
public sealed class ListRules(ActionRegistry registry) : IQuery<ListRulesInput, IReadOnlyList<RuleDto>>
{
    public async Task<OneOf<IReadOnlyList<RuleDto>>> Run(ListRulesInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        var groups = registry.All
            .SelectMany(a => a.Rules.Select(rule => (Rule: rule, Action: a)))
            .GroupBy(x => x.Rule, x => x.Action)
            .Select(g => (Rule: g.Key, Actions: g.Select(a => a.Name).ToList(), ConcernsMe: g.Any(a => ctx.User is not { } user || user.Can(a.Permission))))
            .Where(r => input.Action is null || r.Actions.Contains(input.Action, StringComparer.Ordinal))
            .Where(r => input.Topic is null || r.Rule.Topic.Id == input.Topic)
            .Where(r => input.Strength is null || r.Rule.Strength == input.Strength)
            .Where(r => input.SourceType is null || r.Rule.Sources.Any(s => s.Weight == SourceWeight.Binding && s.Type == input.SourceType))
            .Where(r => input.ConcernsMe is null || r.ConcernsMe == input.ConcernsMe)
            .Where(r => string.IsNullOrWhiteSpace(input.Search) || Matches(r.Rule, input.Search.Trim()))
            .OrderBy(r => r.Rule.Id, StringComparer.Ordinal)
            .ToList();

        List<RuleDto> rules = [];
        foreach (var (rule, actions, concernsMe) in groups)
        {
            var values = await StandardValues(rule, ctx);
            rules.Add(new RuleDto(
                rule.Id, rule.Strength, RuleText.Render(rule, values), rule.Owner, TopicDto.From(rule.Topic), rule.ValidFrom, rule.ValidTo,
                rule.IsInForce(now), rule.Sources, actions, [.. values.Select(RuleSettingDto.From)], concernsMe));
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
