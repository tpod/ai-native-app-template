using System.Reflection;
using System.Text.RegularExpressions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>Every business rule says where it comes from and guards something. <see cref="CoverageTests"/> checks that it is tested.</summary>
public sealed partial class BusinessRuleTests
{
    private static readonly Assembly Domain = typeof(Entity<>).Assembly;

    [Fact(Skip = GuardConditions.NoRuleReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasRules))]
    public void BusinessRules_AreCompleteAndSourced()
    {
        var rules = DeclaredRules(Domain);
        rules.ShouldNotBeEmpty();

        var problems = rules.SelectMany(Problems).ToList();

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    /// <summary>A rule id shares the <c>[Covers]</c> column with error codes, so the two must not collide either.</summary>
    [Fact(Skip = GuardConditions.NoRuleReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasRules))]
    public void BusinessRuleIds_AreUniqueAndNoErrorCode()
    {
        var ids = DeclaredRules(Domain).Select(r => r.Id).ToList();
        ids.ShouldNotBeEmpty();
        var codes = Domain.GetTypes().Where(t => !t.IsAbstract && typeof(AppError).IsAssignableFrom(t)).Select(t => ErrorMetadata.For(t).Code).ToList();
        codes.ShouldNotBeEmpty();

        ids.ShouldBeUnique();
        ids.Intersect(codes, StringComparer.Ordinal).ShouldBeEmpty();
    }

    [Fact(Skip = GuardConditions.NoRuleReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasRules))]
    public void BusinessRules_EachGuardAnAction()
    {
        var declared = DeclaredRules(Domain);
        declared.ShouldNotBeEmpty();
        var guarding = CoverageTests.BuildRegistry().All.SelectMany(a => a.Rules).ToHashSet();

        var unused = declared.Where(r => !guarding.Contains(r)).Select(r => r.Id).ToList();
        unused.ShouldBeEmpty($"Rules no action lists in its Rules property: {string.Join(", ", unused)}");

        var undeclared = guarding.Except(declared).Select(r => r.Id).ToList();
        undeclared.ShouldBeEmpty($"Declare each rule as a static readonly field in the Domain: {string.Join(", ", undeclared)}");
    }

    /// <summary>A rule whose number is a setting names it in its statement, and names no setting it does not declare.</summary>
    [Fact(Skip = GuardConditions.NoRuleReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasRules))]
    public void RuleStatements_PlaceholdersMatchSettings()
    {
        var rules = DeclaredRules(Domain);
        rules.ShouldNotBeEmpty();

        var problems = rules.SelectMany(SettingProblems).ToList();

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    /// <summary>Proves that each check in <see cref="Problems"/> finds its mistake.</summary>
    [Theory]
    [MemberData(nameof(BadRules))]
    public void Problems_BadRule_AreReported(string expected, HardRule rule)
        => Problems(rule).ShouldHaveSingleItem().ShouldContain(expected);

    public static TheoryData<string, HardRule> BadRules() => new()
    {
        { "id", Rule(id: "NoDot") },
        { "statement", Rule(statement: " ") },
        { "owner", Rule(owner: "") },
        { "binding source", Rule(sources: []) },
        { "binding source", Rule(sources: [new(SourceType.InternalDecision, "Decision 1", null, SourceWeight.Background, "Why")]) },
        { "reference", Rule(sources: [new(SourceType.InternalDecision, "", null, SourceWeight.Binding, "The whole rule")]) },
        { "establishes", Rule(sources: [new(SourceType.InternalDecision, "Decision 1", null, SourceWeight.Binding, "")]) },
        { "link", Rule(sources: [new(SourceType.Law, "Act 1", null, SourceWeight.Binding, "The whole rule")]) },
        { "link", Rule(sources: [new(SourceType.InternalDecision, "Decision 1", new Uri("javascript:alert(1)"), SourceWeight.Binding, "The whole rule")]) },
        { "valid", Rule(validTo: DateTimeOffset.UnixEpoch) },
        { "names {sample.limit}", Rule(statement: "At most {sample.limit} items.") },
        { "never names", Rule(settings: [SampleLimit]) },
        { "null", Rule(settings: [null!]) },
    };

    private static readonly Setting<int> SampleLimit = new()
    {
        Name = "sample.limit",
        Label = "Sample limit",
        Description = "A limit for these tests.",
        Unit = "items",
        Owner = "Owner",
        Topic = UserTopics.Users,
        Default = 10,
    };

    /// <summary>Every rule held by a static field, public or not.</summary>
    internal static List<BusinessRule> DeclaredRules(Assembly assembly)
        => [.. assembly.GetTypes().Where(t => !t.ContainsGenericParameters)
            .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(f => typeof(BusinessRule).IsAssignableFrom(f.FieldType))
            .Select(f => (BusinessRule)f.GetValue(null)!)];

    private static IEnumerable<string> Problems(BusinessRule rule)
    {
        if (!IdPattern().IsMatch(rule.Id))
        {
            yield return $"{rule.Id}: id must be lowercase dotted, e.g. project.archive_needs_tasks_done";
        }

        if (string.IsNullOrWhiteSpace(rule.Statement))
        {
            yield return $"{rule.Id}: statement must be non-empty";
        }

        if (string.IsNullOrWhiteSpace(rule.Owner))
        {
            yield return $"{rule.Id}: owner must be non-empty";
        }

        if (rule.ValidTo <= rule.ValidFrom)
        {
            yield return $"{rule.Id}: valid to must be later than valid from";
        }

        if (!rule.Sources.Any(s => s.Weight == SourceWeight.Binding))
        {
            yield return $"{rule.Id}: needs at least one binding source";
        }

        foreach (var source in rule.Sources)
        {
            if (string.IsNullOrWhiteSpace(source.Reference))
            {
                yield return $"{rule.Id}: a source reference must be non-empty";
            }

            if (string.IsNullOrWhiteSpace(source.Establishes))
            {
                yield return $"{rule.Id}: source '{source.Reference}' must say what it establishes";
            }

            if (source.Link is null ? source.Type is not (SourceType.InternalDecision or SourceType.Contract) : source.Link is not { IsAbsoluteUri: true, Scheme: "http" or "https" })
            {
                yield return $"{rule.Id}: source '{source.Reference}' needs an absolute http(s) link (only an internal decision or a contract may have none)";
            }
        }

        foreach (var problem in SettingProblems(rule))
        {
            yield return problem;
        }
    }

    private static IEnumerable<string> SettingProblems(BusinessRule rule)
    {
        // A null entry means two classes read each other's static fields while they start: declare the setting first.
        if (rule.Settings.Any(s => s is null))
        {
            yield return $"{rule.Id}: a setting in Settings is null; its declaring class started after the rule's";
            yield break;
        }

        var named = RuleText.PlaceholdersOf(rule.Statement);
        foreach (var name in named.Where(n => rule.Settings.All(s => s.Name != n)))
        {
            yield return $"{rule.Id}: the statement names {{{name}}}, which is not in Settings";
        }

        foreach (var setting in rule.Settings.Where(s => !named.Contains(s.Name)))
        {
            yield return $"{rule.Id}: the statement never names the setting {setting.Name}; write {{{setting.Name}}} where its value belongs";
        }
    }

    private static HardRule Rule(
        string id = "sample.rule",
        string statement = "Statement.",
        string owner = "Owner",
        DateTimeOffset? validTo = null,
        IReadOnlyList<RuleSource>? sources = null,
        IReadOnlyList<ISetting>? settings = null) => new()
        {
            Id = id,
            Statement = statement,
            Owner = owner,
            Topic = UserTopics.Users,
            ValidFrom = DateTimeOffset.UnixEpoch,
            ValidTo = validTo,
            Sources = sources ?? [new(SourceType.InternalDecision, "Decision 1", null, SourceWeight.Binding, "The whole rule")],
            Settings = settings ?? [],
        };

    [GeneratedRegex(@"^[a-z_]+\.[a-z_]+$")]
    private static partial Regex IdPattern();
}
