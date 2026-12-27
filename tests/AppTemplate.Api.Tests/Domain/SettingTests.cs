using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class SettingTests
{
    private static readonly HardRule Cap = new()
    {
        Id = "test.cap",
        Statement = "Never more than 50.",
        Owner = "Owner",
        Topic = TestSettings.Topic,
        ValidFrom = DateTimeOffset.UnixEpoch,
        Sources = [new(SourceType.InternalDecision, "Decision 1", null, SourceWeight.Binding, "The cap")],
    };

    private static readonly Setting<int> Limit = new()
    {
        Name = "test.limit",
        Label = "Limit",
        Description = "A limit.",
        Unit = "tasks",
        Owner = "Owner",
        Topic = TestSettings.Topic,
        Default = 10,
        Min = SettingBound.Of(1, "Room for one."),
        Max = SettingBound.Of(50, Cap),
    };

    private static readonly Setting<decimal> Rate = new()
    {
        Name = "test.rate", Label = "Rate", Description = "A rate.", Unit = "percent", Owner = "Owner", Topic = TestSettings.Topic, Default = 7.5m,
    };

    private static readonly Setting<TimeSpan> Window = new()
    {
        Name = "test.window", Label = "Window", Description = "A window.", Unit = "", Owner = "Owner", Topic = TestSettings.Topic, Default = TimeSpan.FromDays(3),
    };

    private static readonly Setting<TimeOnly> Cutoff = new()
    {
        Name = "test.cutoff", Label = "Cutoff", Description = "A time.", Unit = "", Owner = "Owner", Topic = TestSettings.Topic, Default = new TimeOnly(17, 0),
    };

    [Fact]
    public void Parse_InvariantDecimal_Accepts()
        => Rate.Parse("7.5").AsT0.ShouldBe(7.5m);

    [Theory]
    [InlineData("7,5")]
    [InlineData(" 10 ")]
    [InlineData("10 tasks")]
    [InlineData("1e3")]
    [InlineData("")]
    public void Parse_LocalOrPaddedText_Refuses(string raw)
    {
        var error = Limit.Parse(raw).AsT1;

        error.Code.ShouldBe("setting.value_invalid");
        error.Suggestion.ShouldContain("a whole number such as 10");
    }

    [Fact]
    public void Parse_CommaDecimal_RefusesWithPointSuggestion()
        => Rate.Parse("7,5").AsT1.Suggestion.ShouldContain("7.5");

    [Fact]
    public void Format_ThenParse_RoundTripsInt()
    {
        Limit.Format(10).ShouldBe("10");
        Limit.Parse("10").AsT0.ShouldBe(10);
    }

    [Fact]
    public void Format_ThenParse_RoundTripsDecimal()
    {
        Rate.Format(7.5m).ShouldBe("7.5");
        Rate.Parse("7.5").AsT0.ShouldBe(7.5m);
    }

    [Fact]
    public void Format_ThenParse_RoundTripsTimeSpan()
    {
        Window.Format(TimeSpan.FromDays(3)).ShouldBe("3.00:00:00");
        Window.Parse("3.00:00:00").AsT0.ShouldBe(TimeSpan.FromDays(3));
    }

    [Fact]
    public void Format_ThenParse_RoundTripsTimeOnly()
    {
        Cutoff.Format(new TimeOnly(17, 0)).ShouldBe("17:00");
        Cutoff.Parse("17:00").AsT0.ShouldBe(new TimeOnly(17, 0));
    }

    [Fact]
    public void Format_ThenParse_KeepsSecondsOfTimeOnly()
    {
        var time = new TimeOnly(17, 0, 30);

        Cutoff.Format(time).ShouldBe("17:00:30");
        Cutoff.Parse(Cutoff.Format(time)).AsT0.ShouldBe(time);
    }

    [Fact]
    public void Clamp_AboveMax_ReturnsMaxAndClamped()
        => Limit.Clamp(80).ShouldBe((50, true));

    [Fact]
    public void Clamp_InRange_ReturnsSameAndNotClamped()
        => Limit.Clamp(20).ShouldBe((20, false));

    [Fact]
    public void Normalize_OutOfRange_ReturnsOutOfRangeError()
    {
        var error = Limit.Normalize("51").AsT1;

        error.Code.ShouldBe("setting.out_of_range");
        error.Message.ShouldContain("1");
        error.Message.ShouldContain("50");
    }

    [Fact]
    public void Normalize_InRange_ReturnsCanonicalText()
        => Rate.Normalize("7.50").AsT0.ShouldBe("7.50");

    [Fact]
    public void Describe_RuleSetMax_ExposesRuleAndText()
    {
        ISetting setting = Limit;

        setting.MaxText.ShouldBe("50");
        setting.MaxSetBy.ShouldBe(Cap);
        setting.MinReason.ShouldBe("Room for one.");
        setting.TypeName.ShouldBe("int");
        setting.DefaultText.ShouldBe("10");
    }

    [Fact]
    public void Declarations_In_FindsStaticFieldsInNameOrder()
    {
        var found = SettingDeclarations.In(typeof(Holder));

        found.Select(s => s.Name).ShouldBe(["h.a", "h.b"]);
    }

    private static class Holder
    {
        public static readonly Setting<int> B = new() { Name = "h.b", Label = "B", Description = "B", Unit = "", Owner = "O", Topic = TestSettings.Topic, Default = 1 };
        public static readonly Setting<int> A = new() { Name = "h.a", Label = "A", Description = "A", Unit = "", Owner = "O", Topic = TestSettings.Topic, Default = 1 };
    }
}
