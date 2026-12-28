using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// The real app on a real Postgres database: Program's own <c>UseNpgsql</c> registration, no service replacement.
/// Only the connection string, the preview signing key, the test sign-in and optional extra services come from the test. The database
/// arrives already migrated (<see cref="PostgresContainerFixture.CreateDatabaseAsync"/> clones it from the run's
/// template). The background workers stay idle so tests drain and poll deterministically.
/// </summary>
public sealed class PostgresApiFactory(string connectionString, Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    private const string SigningKey = "test-signing-key-0123456789abcdef-0123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" keeps Program's Development-only Migrate from running; the template is already migrated.
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:appdb", connectionString);
        builder.UseSetting("Preview:SigningKey", SigningKey);
        builder.UseSetting("Outbox:WorkerEnabled", "false");
        builder.UseSetting("LiveUpdates:WorkerEnabled", "false");
        builder.UseSetting("Scheduler:WorkerEnabled", "false");

        // The seeder would write setting rows in the background, into the history these tests count.
        builder.UseSetting("Settings:SeedOnStartup", "false");
        builder.ConfigureTestServices(services =>
        {
            TestAuth.Register(services);
            configureServices?.Invoke(services);
        });
    }
}
