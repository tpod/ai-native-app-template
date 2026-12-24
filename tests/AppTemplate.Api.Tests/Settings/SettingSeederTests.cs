using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using AppTemplate.Api.Settings;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Settings;

/// <summary>
/// The seeder as the app runs it: on at startup, against a database that is not ready until the test opens
/// <see cref="_gate"/>. The gate also keeps the seeder off the shared SQLite connection while the factory migrates it.
/// </summary>
public sealed class SettingSeederTests : ApiTestBase
{
    private readonly DatabaseGate _gate = new();
    private readonly LogCapture _logs = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = new ApiFactory(includeFixtures: false, seedSettings: false);
        factory.Settings["Settings:SeedOnStartup"] = "true";
        factory.Interceptors.Add(_gate);
        return factory;
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        TestSettings.Register(services);
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Seeder_DatabaseNotReady_RetriesThenSeeds()
    {
        Factory.ReadSettingRecord("test.limit", "standard", Guid.Empty).ShouldBeNull();

        await OpenAndWaitForSeeding();

        _logs.Messages.ShouldContain(m => m.Contains("Storing setting defaults failed", StringComparison.Ordinal));
        Factory.ReadSettingRecord("test.limit", "standard", Guid.Empty).ShouldNotBeNull().Entries.Single().Value.ShouldBe("10");
        Factory.ReadSettingRecord("test.window", "standard", Guid.Empty).ShouldNotBeNull();
    }

    [Fact]
    public async Task Health_BeforeSeeded_Unhealthy_AfterSeeded_Healthy()
    {
        (await Client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);

        await OpenAndWaitForSeeding();

        (await Client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Report_ChangedDefault_LogsWarning()
    {
        Factory.InsertSettingRecord("test.limit", "standard", Guid.Empty, ("12", Factory.Time.GetUtcNow().AddDays(-1)));

        await OpenAndWaitForSeeding();

        _logs.Messages.ShouldContain(m => m.Contains("test.limit declares the default 10, but its first stored value is 12", StringComparison.Ordinal));
    }

    /// <summary>Waits for the seeder's first, refused try, opens the database, then moves the clock past each retry delay until the seeder is done.</summary>
    private async Task OpenAndWaitForSeeding()
    {
        var seeder = Factory.Services.GetRequiredService<SettingSeeder>();
        await _gate.Refused.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        _gate.Open = true;
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!seeder.Completed.IsCompleted && DateTime.UtcNow < deadline)
        {
            Factory.Time.Advance(TimeSpan.FromMinutes(1));
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        await seeder.Completed.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
    }

    /// <summary>Fails every command of the app's contexts until it is open, as an unreachable database would.</summary>
    private sealed class DatabaseGate : DbCommandInterceptor
    {
        public volatile bool Open;

        /// <summary>Completes when the gate has refused its first command, so a test can open it only after a failed try.</summary>
        public TaskCompletionSource Refused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(ReaderExecuting(command, eventData, result));

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            if (Open)
            {
                return result;
            }

            Refused.TrySetResult();
            throw new InvalidOperationException("The database is not reachable yet.");
        }
    }

    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
