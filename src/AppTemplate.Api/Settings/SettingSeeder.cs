using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Settings;

/// <summary>
/// Stores each declared setting's default as its first standard value, through <c>seed_setting</c>, so a later deploy
/// that changes a default never rewrites what applied before. Retries with backoff (1 s doubling to 1 min) until every
/// setting is stored, for example while the database is not reachable yet, then writes the startup report.
/// </summary>
public sealed partial class SettingSeeder(
    SettingCatalog catalog,
    ActionRunner runner,
    IServiceScopeFactory scopes,
    SettingStartupReport report,
    TimeProvider time,
    IOptions<SettingsOptions> options,
    ILogger<SettingSeeder> logger) : BackgroundService
{
    public const string Reason = "Default from the setting's declaration";

    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(1);

    private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once every declared setting has a stored standard value and the report is written.</summary>
    public Task Completed => _completed.Task;

    /// <summary>True once seeding is done, or when it is switched off.</summary>
    public bool IsComplete => _completed.Task.IsCompletedSuccessfully || !options.Value.SeedOnStartup;

    /// <summary>Seeds every setting without a stored standard value. True when all are stored.</summary>
    public async Task<bool> SeedOnceAsync(CancellationToken ct)
    {
        List<string> stored;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            stored = await db.SettingRecords.AsNoTracking()
                .Where(r => r.Level == SettingLevel.Standard.Name)
                .Select(r => r.Name)
                .ToListAsync(ct);
        }

        var done = true;
        foreach (var setting in catalog.All.Where(s => !stored.Contains(s.Name)))
        {
            var result = await runner.RunAsync("seed_setting", new { name = setting.Name }, Reason, ct, Cause.Job("setting-seed"));

            // preview.stale: another instance seeded it in between, which is the goal.
            if (result.TryPickT1(out var error, out _) && error.Code != "preview.stale")
            {
                LogSeedRefused(setting.Name, error.Code, error.Message);
                done = false;
            }
        }

        return done;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.SeedOnStartup)
        {
            return;
        }

        var delay = FirstDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await SeedOnceAsync(stoppingToken))
                {
                    await report.WriteAsync(stoppingToken);
                    _completed.TrySetResult();
                    return;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // A top-level loop: log and retry, the database may not be reachable yet.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogSeedFailed(ex, delay);
            }

            try
            {
                await Task.Delay(delay, time, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            delay = delay * 2 > MaxDelay ? MaxDelay : delay * 2;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Storing the default of setting {Name} was refused: {Code} {Detail}")]
    private partial void LogSeedRefused(string name, string code, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Storing setting defaults failed; retrying in {Delay}")]
    private partial void LogSeedFailed(Exception exception, TimeSpan delay);
}
