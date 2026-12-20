using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Auth;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// The background worker drives the poller by itself. Here and not in the fast suite, because there every context
/// shares one SQLite connection, which a worker and a request must not use at the same time.
/// </summary>
public sealed class ChangeFeedWorkerTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    protected override void ConfigureServices(IServiceCollection services)
        => services.Configure<LiveUpdateOptions>(o => o.WorkerEnabled = true);

    [Fact]
    public async Task Worker_Running_DeliversChangeWithoutAPollByHand()
    {
        using var admin = Services.GetRequiredService<ChangeHub>()
            .Subscribe(new CallerIdentity(UserId.From(AdminId), AppScopes.All), types: null);
        (await admin.RefreshAccessAsync(Ct)).ShouldBeTrue();

        var batch = await RegisterAndRead(admin, "alice");
        if (batch.Reset == ResetKind.Keep)
        {
            // The subscription was there before the first poll, which resets it once. The next change is a normal one.
            // Alice's row may not have been polled yet, so her hint can arrive in the same batch as Bob's.
            batch = await RegisterAndRead(admin, "bob");
        }

        batch.Reset.ShouldBe(ResetKind.None);
        batch.Changes.ShouldNotBeEmpty();
        batch.Changes.ShouldAllBe(c => c.Type == "User");
    }

    private async Task<ChangeBatch> RegisterAndRead(ChangeSubscription subscription, string name)
    {
        await PreviewAndExecute("register_user", new { name, issuer = "idp", subject = name });
        return (await subscription.ReadAsync(Patience, Ct)).ShouldNotBeNull();
    }
}
