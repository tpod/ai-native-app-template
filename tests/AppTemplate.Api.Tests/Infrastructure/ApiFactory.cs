using AppTemplate.Api.Data;
using AppTemplate.Api.Features.Settings;
using AppTemplate.Api.Settings;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Domain.Users;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <param name="includeFixtures">Registers the Notes fixture (handlers, validators, event recorder, model contributor). Off for hosts that must see only the real app.</param>
/// <param name="webRoot">When set, the host serves static files and the SPA fallback from this directory.</param>
/// <param name="testSignIn">Adds the <see cref="TestAuth"/> scheme and the administrator <see cref="AdminId"/>. Off for hosts that must see only the app's own sign-in.</param>
/// <param name="environment">The host environment. "Testing" keeps Program's Development-only Migrate from running; this factory owns migration.</param>
/// <param name="seedSettings">
/// Stores every declared setting's default straight into the database once it is migrated, as the app's seeder would,
/// but without history. Off for the tests of the seeder and <c>seed_setting</c> themselves.
/// </param>
public sealed class ApiFactory(bool includeFixtures = true, string? webRoot = null, bool testSignIn = true, string environment = "Testing", bool seedSettings = true)
    : WebApplicationFactory<Program>, IAsyncDisposable
{
    public const string SigningKey = "test-signing-key-0123456789abcdef-0123";

    private readonly SqliteTestDatabase _database = new();
    private readonly ITestOutputHelper? _output = TestContext.Current.TestOutputHelper;

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public ActivityCapture Activities { get; } = new();

    /// <summary>When the declared defaults are stored, with <c>seedSettings</c>: a millisecond before the clock's start.</summary>
    public DateTimeOffset SettingsSeededAt => new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMilliseconds(-1);

    /// <summary>Configuration keys added to the host (in-memory, highest priority). Change them before the host builds.</summary>
    /// <remarks>
    /// The background workers stay idle: tests deliver with <c>DrainOutboxAsync()</c> and poll the change feed themselves,
    /// deterministically. Webhooks go one
    /// at a time, because every context here shares one SQLite connection.
    /// </remarks>
    public Dictionary<string, string?> Settings { get; } = new()
    {
        ["Preview:SigningKey"] = SigningKey,
        ["Outbox:WorkerEnabled"] = "false",
        ["Outbox:WebhookConcurrency"] = "1",
        ["LiveUpdates:WorkerEnabled"] = "false",
        ["Scheduler:WorkerEnabled"] = "false",

        // Running seed_setting on every host would cost a pipeline run per setting; CreateHost inserts the rows instead.
        ["Settings:SeedOnStartup"] = "false",
    };

    /// <summary>
    /// Settings that Program reads while it starts, such as <c>Auth:Provider</c>; <see cref="Settings"/> arrive too late
    /// for those. Change them before the host builds.
    /// </summary>
    public Dictionary<string, string> HostSettings { get; } = [];

    /// <summary>The administrator every <see cref="ApiTestBase"/> test is signed in as. Set once the host is built.</summary>
    public Guid AdminId { get; private set; }

    /// <summary>EF Core interceptors added to every context, for example to change a row just before a save.</summary>
    public List<IInterceptor> Interceptors { get; } = [];

    /// <summary>Lets a later task register extra services (for example an <see cref="IModelContributor"/>) before the host builds.</summary>
    public Action<IServiceCollection>? ConfigureTestServices { get; set; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        foreach (var (key, value) in HostSettings)
        {
            builder.UseSetting(key, value);
        }

        if (webRoot is not null)
        {
            builder.UseWebRoot(webRoot);
        }

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(Settings));
        builder.ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddProvider(new TestOutputLoggerProvider(_output));
        });
        builder.ConfigureServices(services =>
        {
            // The app registers Postgres; the fast suite swaps in SQLite. Remove every piece of the Postgres
            // registration, including EF 10's IDbContextOptionsConfiguration, so Npgsql is never configured.
            services.RemoveAll<AppDbContext>();
            services.RemoveAll<PostgresAppDbContext>();
            services.RemoveAll<DbContextOptions<PostgresAppDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<PostgresAppDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.AddScoped(_ => new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite(_database.Connection).AddInterceptors(Interceptors).Options);
            services.AddScoped<DbContextOptions>(sp => sp.GetRequiredService<DbContextOptions<SqliteAppDbContext>>());
            services.AddScoped<AppDbContext, SqliteAppDbContext>();

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);

            if (includeFixtures)
            {
                NoteFixture.Register(services);
            }

            if (testSignIn)
            {
                TestAuth.Register(services);
            }

            ConfigureTestServices?.Invoke(services);
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);
        using var scope = host.Services.CreateScope();
        _database.Migrate(scope.ServiceProvider.GetServices<IModelContributor>());
        if (seedSettings)
        {
            using var db = _database.NewContext();
            // Stored just before the test starts: the clock stands still, so a change made "now" must come later.
            TestSettingRows.SeedDefaults(db, SettingsSeededAt, scope.ServiceProvider.GetRequiredService<SettingCatalog>().All);
        }

        if (testSignIn)
        {
            AdminId = CreateUser(TestUsers.AdminName, Role.Admin);
        }

        return host;
    }

    /// <summary>Adds a user straight to the database. Sign in with <see cref="ApiTestBase.SignInAs"/>.</summary>
    public Guid CreateUser(string name, params Role[] roles)
    {
        using var db = _database.NewContext();
        return TestUsers.Insert(db, name, roles);
    }

    /// <summary>Gives the user exactly these roles.</summary>
    public void SetRoles(Guid userId, params Role[] roles)
    {
        using var db = _database.NewContext();
        TestUsers.SetRoles(db, userId, roles);
    }

    /// <summary>Gives the user a new version, as any committed change to them does.</summary>
    public void BumpVersion(Guid userId)
    {
        using var db = _database.NewContext();
        TestUsers.BumpVersion(db, userId);
    }

    /// <summary>
    /// Adds a setting record straight to the database, without history. Each entry starts at its moment: one in the past
    /// is stored as committed then, one in the future as planned. Returns the entry ids in order.
    /// </summary>
    public IReadOnlyList<Guid> InsertSettingRecord(string name, string level, Guid scopeId, params (string? Value, DateTimeOffset Start)[] entries)
    {
        using var db = _database.NewContext();
        return TestSettingRows.Insert(db, Time.GetUtcNow(), name, level, scopeId, entries);
    }

    /// <summary>The stored record for the setting, level and scope, or null.</summary>
    public SettingRecordDto? ReadSettingRecord(string name, string level, Guid scopeId)
    {
        using var db = _database.NewContext();
        return db.SettingRecords.Include(r => r.Entries).SingleOrDefault(r => r.Name == name && r.Level == level && r.ScopeId == scopeId) is { } record
            ? SettingRecordDto.From(record)
            : null;
    }

    /// <summary>The id of the stored record for the setting, level and scope.</summary>
    public Guid SettingRecordIdOf(string name, string level, Guid scopeId)
    {
        using var db = _database.NewContext();
        return db.SettingRecords.Single(r => r.Name == name && r.Level == level && r.ScopeId == scopeId).Id.Value;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Activities.Dispose();
        _database.Dispose();
        GC.SuppressFinalize(this);
    }
}
