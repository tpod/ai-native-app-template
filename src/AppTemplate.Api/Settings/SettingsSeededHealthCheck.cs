using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AppTemplate.Api.Settings;

/// <summary>Not ready until every declared setting has a stored standard value. Not tagged <c>live</c>: it counts for <c>/health</c> only.</summary>
public sealed class SettingsSeededHealthCheck(SettingSeeder seeder) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(seeder.IsComplete
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Unhealthy("The defaults of the declared settings are not stored yet."));
}
