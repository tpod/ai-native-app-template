using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Common.Rules;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class RuleStatementTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly SoftRule Rule = new()
    {
        Id = "test.statement",
        Statement = "At most {test.limit} at once; above {test.limit:unit} it waits.",
        Owner = "Test team",
        Topic = TestSettings.Topic,
        ValidFrom = DateTimeOffset.UnixEpoch,
        Sources = [new(SourceType.InternalDecision, "Test decision", null, SourceWeight.Binding, "The rule")],
        Settings = [TestSettings.Limit],
    };

    [Fact]
    public void Render_ReplacesPlaceholderWithValueAndUnit()
    {
        var limit = TestSettings.Limit.Resolve([], Now);

        RuleText.Render(Rule, [limit]).ShouldBe("At most 10 at once; above 10 items it waits.");
    }

    [Fact]
    public void Render_ValueMissing_Throws()
        => Should.Throw<InvalidOperationException>(() => RuleText.Render(Rule, [])).Message.ShouldContain("test.limit");

    [Fact]
    public void BrokenRule_From_UsesRenderedStatement()
    {
        var finding = Rule.When(Now, broken: true, "Too many.", "Wait.", settings: [TestSettings.Limit.Resolve([], Now)]);

        BrokenRule.From(finding).Statement.ShouldBe("At most 10 at once; above 10 items it waits.");
    }

    [Fact]
    public void BrokenRule_From_RuleWithoutSettings_KeepsStatement()
    {
        var plain = new HardRule
        {
            Id = "test.plain",
            Statement = "Never on {Sundays}.",
            Owner = "Test team",
            Topic = TestSettings.Topic,
            ValidFrom = DateTimeOffset.UnixEpoch,
            Sources = [new(SourceType.InternalDecision, "Test decision", null, SourceWeight.Binding, "The rule")],
        };

        BrokenRule.From(plain.When(Now, broken: true, "Sunday.", "Wait.")).Statement.ShouldBe("Never on {Sundays}.");
    }
}
