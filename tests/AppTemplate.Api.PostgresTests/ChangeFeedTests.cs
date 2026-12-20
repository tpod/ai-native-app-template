using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// Postgres hands out identity values before commit. SQLite has one writer at a time, so only Postgres can show a lower
/// id that becomes visible after a higher one.
/// </summary>
public sealed class ChangeFeedTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Poll_LowerIdCommitsLater_IsStillDelivered()
    {
        await Poll();
        using var admin = Services.GetRequiredService<ChangeHub>()
            .Subscribe(new CallerIdentity(UserId.From(AdminId), AppScopes.All), types: null);
        (await admin.RefreshAccessAsync(Ct)).ShouldBeTrue();

        await using var slow = NewContext();
        await using var transaction = await slow.Database.BeginTransactionAsync(Ct);
        var late = LateEntry();
        slow.History.Add(late);
        await slow.SaveChangesAsync(Ct);

        await PreviewAndExecute("register_user", new { name = "Alice", issuer = "idp", subject = "alice-1" });
        await Poll();
        var first = (await admin.ReadAsync(Heartbeat, Ct)).ShouldNotBeNull();
        var registered = first.Changes.ShouldHaveSingleItem();
        registered.Type.ShouldBe("User");
        registered.Id.ShouldNotBe(late.AggregateId);

        await transaction.CommitAsync(Ct);
        await Poll();

        var second = (await admin.ReadAsync(Heartbeat, Ct)).ShouldNotBeNull();
        second.Changes.ShouldBe([new ChangeHint("User", late.AggregateId, 1)]);
        await using var db = NewContext();
        var registeredRow = await db.History.SingleAsync(h => h.AggregateId == registered.Id, Ct);
        late.Id.ShouldBeLessThan(registeredRow.Id);
    }

    private Task Poll() => Services.GetRequiredService<ChangeFeedPoller>().PollOnceAsync(Ct);

    private static HistoryEntry LateEntry() => new(
        aggregateType: "User",
        aggregateId: Guid.NewGuid().ToString("D"),
        aggregateVersion: 1,
        eventType: "user.registered",
        eventVersion: 1,
        payload: "{}",
        occurredAt: DateTimeOffset.UtcNow,
        executionId: Guid.NewGuid(),
        action: "register_user",
        channel: "in_process",
        client: null,
        userId: null,
        reason: null,
        traceId: null,
        accessGroup: null,
        previousAccessGroup: null);
}
