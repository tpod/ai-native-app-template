using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Settings;
using AppTemplate.Api.Tests.Actions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using AppTemplate.Domain.Common.Settings;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

public sealed class ScheduleCatalogTests
{
    private static Setting<int> Limit(string name, int min) => new()
    {
        Name = name, Label = name, Description = name, Unit = "", Owner = "Test", Topic = new Topic("test", "Test"),
        Default = 5, Min = SettingBound.Of(min, "Test."),
    };

    private static class Good
    {
        public static readonly Setting<int> PerHour = Limit("test.per_hour", 1);
        public static readonly ScheduleGroup Group = new("good", "Good", PerHour);
    }

    private static class Twice
    {
        public static readonly ScheduleGroup Group = new("good", "Good again", Good.PerHour);
    }

    private static class Wrong
    {
        public static readonly Setting<int> Zero = Limit("test.zero", 0);
        public static readonly ScheduleGroup BadName = new("Bad Name", "Bad", Good.PerHour);
        public static readonly ScheduleGroup NoMinimum = new("no-minimum", "No minimum", Zero);
        public static readonly ScheduleGroup Undeclared = new("undeclared", "Undeclared", Limit("test.unknown", 1));
    }

    private static ScheduleCatalog Build(params Type[] holders)
    {
        var settings = new SettingCatalogOptions();
        settings.Assemblies.Clear();
        settings.Types.AddRange([typeof(Good), .. holders.Except([typeof(Good)])]);
        var groups = new ScheduleCatalogOptions();
        groups.Assemblies.Clear();
        groups.Types.AddRange(holders);
        var registry = ActionRegistry.Build([typeof(ActionRegistryTests.SchedulableUpgraded), typeof(ActionRegistryTests.ValidQuery)], _ => false);
        return new ScheduleCatalog(registry, new SettingCatalog(Options.Create(settings)), Options.Create(groups));
    }

    [Fact]
    public void Find_DeclaredGroupAndAction_ReturnsThem()
    {
        var catalog = Build(typeof(Good));

        catalog.FindGroup("good").ShouldBe(Good.Group);
        catalog.FindGroup("other").ShouldBeNull();
        catalog.FindByInput(typeof(ActionRegistryTests.SampleInput)).ShouldNotBeNull().Version.ShouldBe(2);
        catalog.FindByInput(typeof(string)).ShouldBeNull();
    }

    [Fact]
    public void FindByStoredName_FormerName_FindsTheAction()
    {
        var catalog = Build(typeof(Good));

        catalog.FindByStoredName("schedulable_upgraded").ShouldNotBeNull();
        catalog.FindByStoredName("sample_old_name").ShouldNotBeNull().Action.Name.ShouldBe("schedulable_upgraded");
        catalog.FindByStoredName("sample_list").ShouldBeNull();
    }

    [Fact]
    public void Build_GroupNameTwice_Throws()
        => Should.Throw<InvalidOperationException>(() => Build(typeof(Good), typeof(Twice))).Message.ShouldContain("'good' is declared 2 times");

    [Fact]
    public void Build_WrongGroups_NamesEachProblem()
    {
        var message = Should.Throw<InvalidOperationException>(() => Build(typeof(Wrong))).Message;

        message.ShouldContain("'Bad Name' must match");
        message.ShouldContain("'test.zero' of 'no-minimum' needs a smallest value");
        message.ShouldContain("'test.unknown' of 'undeclared' is not a declared setting");
    }
}
