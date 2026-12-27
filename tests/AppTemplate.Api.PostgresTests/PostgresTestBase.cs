using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AppTemplate.Api.PostgresTests;

/// <summary>
/// A fresh database and host per test, like <c>ApiTestBase</c> in the fast suite, and the same HTTP routes
/// (AGENTS.md, "Preview protocol").
/// </summary>
public abstract class PostgresTestBase(PostgresContainerFixture postgres) : IAsyncLifetime
{
    private string _connectionString = null!;
    private readonly List<PostgresApiFactory> _moreHosts = [];

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected HttpClient Client { get; private set; } = null!;

    /// <summary>The administrator <see cref="Client"/> is signed in as.</summary>
    protected Guid AdminId { get; private set; }

    /// <summary>The app's services, for resolving outbox internals.</summary>
    protected IServiceProvider Services => Host.Services;

    protected PostgresApiFactory Host { get; private set; } = null!;

    public virtual async ValueTask InitializeAsync()
    {
        _connectionString = await postgres.CreateDatabaseAsync();
        Host = new PostgresApiFactory(_connectionString, ConfigureServices);
        Client = Host.CreateClient();
        await using var db = NewContext();
        AdminId = TestUsers.Insert(db, TestUsers.AdminName, Role.Admin);
        TestAuth.SignIn(Client, AdminId);
    }

    /// <summary>Registers extra services (for example a test event handler) before the host builds.</summary>
    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    /// <summary>Another instance of the app on the same database, as behind a load balancer.</summary>
    protected PostgresApiFactory CreateSecondHost()
    {
        var host = new PostgresApiFactory(_connectionString, ConfigureServices);
        _moreHosts.Add(host);
        return host;
    }

    /// <summary>Delivers every claimable outbox row now; the background worker is off in these tests.</summary>
    protected Task<int> DrainOutboxAsync() => Services.GetRequiredService<OutboxProcessor>().DrainAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        foreach (var host in _moreHosts)
        {
            await host.DisposeAsync();
        }

        await Host.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>A context on this test's database, outside the app's DI scope.</summary>
    protected PostgresAppDbContext NewContext()
        => new(new DbContextOptionsBuilder<PostgresAppDbContext>().UseNpgsql(_connectionString).Options, []);

    protected Task<(HttpStatusCode Status, JsonElement Body)> Preview(string action, object input)
        => Post($"/api/actions/{action}/preview", ToObject(input));

    protected Task<(HttpStatusCode Status, JsonElement Body)> Execute(string action, object input, string? token)
    {
        var body = ToObject(input);
        body["previewToken"] = token;
        return Post($"/api/actions/{action}", body);
    }

    protected Task<(HttpStatusCode Status, JsonElement Body)> Query(string name, object input)
        => Post($"/api/queries/{name}", ToObject(input));

    /// <summary>Previews and executes; fails the test if either step does not succeed.</summary>
    protected async Task<JsonElement> PreviewAndExecute(string action, object input)
    {
        var (previewStatus, preview) = await Preview(action, input);
        if (previewStatus != HttpStatusCode.OK)
        {
            throw new InvalidOperationException($"Preview of {action} returned {(int)previewStatus}: {preview}");
        }

        var (status, result) = await Execute(action, input, preview.GetProperty("previewToken").GetString());
        return status == HttpStatusCode.OK
            ? result
            : throw new InvalidOperationException($"Execute of {action} returned {(int)status}: {result}");
    }

    private async Task<(HttpStatusCode, JsonElement)> Post(string path, JsonObject body)
    {
        using var response = await Client.PostAsJsonAsync(path, body, Ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (response.StatusCode, json);
    }

    private static JsonObject ToObject(object input)
        => JsonSerializer.SerializeToNode(input, JsonSerializerOptions.Web) as JsonObject
            ?? throw new ArgumentException("Input must serialize to a JSON object.", nameof(input));
}
