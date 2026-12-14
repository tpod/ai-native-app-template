using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>The refusal counter's upsert on real Postgres: simultaneous refusals never lose a count or fail.</summary>
public sealed class RuleCountTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    private static readonly DateOnly Day = new(2026, 6, 1);

    [Fact]
    public async Task CountRefusalAsync_ManyAtOnce_CountsEveryOne()
    {
        await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Count()));

        await using var db = NewContext();
        (await db.RuleRefusals.SingleAsync(Ct)).Count.ShouldBe(40);
    }

    [Fact]
    public async Task SinceAsync_OverridesAroundTheFirstDay_CountsFromItsStart()
    {
        await using (var db = NewContext())
        {
            var start = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
            db.RuleOverrides.AddRange(
                new RuleOverride(Guid.NewGuid(), "a.rule", "Statement.", "Message.", start.AddTicks(-10)),
                new RuleOverride(Guid.NewGuid(), "a.rule", "Statement.", "Message.", start));
            await db.SaveChangesAsync(Ct);
        }

        await Count();

        await using var scope = Services.CreateAsyncScope();
        var counts = await scope.ServiceProvider.GetRequiredService<RuleCountStore>().SinceAsync(Day, Ct);
        counts.Overrides["a.rule"].ShouldBe(1);
        counts.Refusals["a.rule"].ShouldHaveSingleItem().Count.ShouldBe(1);
    }

    /// <summary>One refusal on its own scope and connection, as the pipeline counts it.</summary>
    private async Task Count()
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RuleCountStore>().CountRefusalAsync("a.rule", "an_action", "http", Day, Ct);
    }
}
