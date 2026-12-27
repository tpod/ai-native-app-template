using System.Text.RegularExpressions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>Every declared setting has a permanent, well-formed name and a default that its own range accepts.</summary>
public sealed partial class SettingTests
{
    [Fact(Skip = GuardConditions.NoSettingReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasSettings))]
    public void SettingNames_AreUniqueAndWellFormed()
    {
        var names = Declared().Select(s => s.Name).ToList();
        names.ShouldNotBeEmpty();

        names.Where(n => !NamePattern().IsMatch(n)).ShouldBeEmpty("Setting names match ^[a-z_]+\\.[a-z_]+$.");
        names.ShouldBeUnique();
    }

    [Fact(Skip = GuardConditions.NoSettingReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasSettings))]
    public void SettingDefaults_AreInsideRangeAndRoundTrip()
    {
        var settings = Declared();
        settings.ShouldNotBeEmpty();

        var problems = settings.SelectMany(Problems).ToList();

        problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
    }

    [Fact(Skip = GuardConditions.NoSettingReason, SkipType = typeof(GuardConditions), SkipUnless = nameof(GuardConditions.DomainHasSettings))]
    public void SettingLevels_DoNotListStandard()
    {
        var settings = Declared();
        settings.ShouldNotBeEmpty();

        settings.Where(s => s.Levels.Any(l => l.Name == SettingLevel.Standard.Name)).Select(s => s.Name)
            .ShouldBeEmpty("Standard is always allowed; Levels lists only the more specific ones.");
    }

    /// <summary>Proves the default check finds its mistakes while the Domain has no setting.</summary>
    [Fact]
    public void Problems_DefaultOutsideRange_IsReported()
        => Problems(new Setting<int> { Name = "a.b", Label = "L", Description = "D", Unit = "", Owner = "O", Topic = UserTopics.Users, Default = 0, Min = SettingBound.Of(1, "r") })
            .ShouldHaveSingleItem().ShouldContain("default");

    [Fact]
    public void Problems_GoodSetting_NoneReported()
        => Problems(new Setting<int> { Name = "a.b", Label = "L", Description = "D", Unit = "", Owner = "O", Topic = UserTopics.Users, Default = 5, Min = SettingBound.Of(1, "r") })
            .ShouldBeEmpty();

    private static IReadOnlyList<ISetting> Declared() => SettingDeclarations.In(typeof(Entity<>).Assembly);

    private static IEnumerable<string> Problems(ISetting setting)
    {
        if (setting.Normalize(setting.DefaultText).TryPickT1(out var error, out var text))
        {
            yield return $"{setting.Name}: the default {setting.DefaultText} is refused by its own range or format: {error.Message}";
        }
        else if (text != setting.DefaultText)
        {
            yield return $"{setting.Name}: the default does not round-trip ({setting.DefaultText} became {text}).";
        }
    }

    [GeneratedRegex("^[a-z_]+\\.[a-z_]+$")]
    private static partial Regex NamePattern();
}
