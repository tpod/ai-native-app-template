using System.Reflection;
using System.Text.RegularExpressions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>Every business rule and setting belongs to one declared topic.</summary>
public sealed partial class TopicTests
{
    private static readonly Assembly Domain = typeof(Entity<>).Assembly;

    [Fact]
    public void Topics_AreUniqueAndWellFormed()
    {
        var topics = Declared();
        topics.ShouldNotBeEmpty();

        topics.Where(t => !IdPattern().IsMatch(t.Id) || string.IsNullOrWhiteSpace(t.Label)).ShouldBeEmpty("A topic has an id like ^[a-z_]+$ and a label.");
        topics.Select(t => t.Id).ShouldBeUnique();
        topics.Select(t => t.Label).ShouldBeUnique();
    }

    [Fact]
    public void RulesAndSettings_UseADeclaredTopic()
    {
        var topics = Declared();
        List<(string Name, Topic? Topic)> used =
        [
            .. BusinessRuleTests.DeclaredRules(Domain).Select(r => (r.Id, (Topic?)r.Topic)),
            .. SettingDeclarations.In(Domain).Select(s => (s.Name, (Topic?)s.Topic)),
        ];
        used.ShouldNotBeEmpty();

        used.Where(u => !topics.Any(t => ReferenceEquals(t, u.Topic))).Select(u => u.Name)
            .ShouldBeEmpty("Use a topic declared in <Aggregate>Topics.cs. A null one means its class started later.");
    }

    private static List<Topic> Declared()
        => [.. Domain.GetTypes().Where(t => !t.ContainsGenericParameters)
            .SelectMany(t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(f => f.FieldType == typeof(Topic))
            .Select(f => (Topic)f.GetValue(null)!)];

    [GeneratedRegex(@"^[a-z_]+\z")]
    private static partial Regex IdPattern();
}
