// example:start
using AppTemplate.Domain.Buildings;
using AppTemplate.Domain.Contractors;
using AppTemplate.Domain.Homes;
using AppTemplate.Domain.Repairs;
using AppTemplate.Domain.WorkOrders;
// example:end
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Scheduling;
using AppTemplate.Domain.Settings;
using AppTemplate.Domain.Users;
using AppTemplate.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace AppTemplate.Api.Data;

/// <summary>
/// The unit of work every action and query uses. Abstract: the app runs on <see cref="PostgresAppDbContext"/>, and
/// the fast test suite on <see cref="SqliteAppDbContext"/>. Each provider subclass owns its migration set and
/// translates provider-neutral annotations (such as <see cref="CaseInsensitiveText"/>) into its own mapping.
/// </summary>
public abstract class AppDbContext(DbContextOptions options, IEnumerable<IModelContributor> contributors)
    : DbContext(options)
{
    private readonly IModelContributor[] _contributors = [.. contributors];

    // example:start
    public DbSet<Building> Buildings => Set<Building>();

    public DbSet<Home> Homes => Set<Home>();

    public DbSet<Contractor> Contractors => Set<Contractor>();

    public DbSet<Repair> Repairs => Set<Repair>();

    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();

    // example:end
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();

    public DbSet<User> Users => Set<User>();

    /// <summary>The agents that users connected. Actions change them; <c>AgentUsageStore</c> keeps when each was last used.</summary>
    public DbSet<AgentConnection> AgentConnections => Set<AgentConnection>();

    /// <summary>The stored values of runtime settings, one record per setting, level and scope.</summary>
    public DbSet<SettingRecord> SettingRecords => Set<SettingRecord>();

    /// <summary>Append-only business history. Only the action pipeline adds rows.</summary>
    public DbSet<HistoryEntry> History => Set<HistoryEntry>();

    /// <summary>The soft rules overridden by committed executes. Append-only, like <see cref="History"/>.</summary>
    public DbSet<RuleOverride> RuleOverrides => Set<RuleOverride>();

    /// <summary>The setting values committed executes read. Append-only, like <see cref="History"/>.</summary>
    public DbSet<SettingUse> SettingUses => Set<SettingUse>();

    /// <summary>Outbox delivery rows. The pipeline adds them; only <c>OutboxStore</c> changes them afterwards.</summary>
    public DbSet<OutboxDelivery> OutboxDeliveries => Set<OutboxDelivery>();

    /// <summary>Actions planned for a later time. Actions change them; <c>ScheduledRunStore</c> keeps their claims.</summary>
    public DbSet<ScheduledRun> ScheduledRuns => Set<ScheduledRun>();

    /// <summary>The records that are paused now.</summary>
    public DbSet<SchedulePause> SchedulePauses => Set<SchedulePause>();

    public DbSet<ScheduleGroupState> ScheduleGroupStates => Set<ScheduleGroupState>();

    internal string ContributorKey => string.Join('|', _contributors.Select(c => c.GetType().AssemblyQualifiedName));

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        => optionsBuilder.ReplaceService<IModelCacheKeyFactory, ContributorModelCacheKeyFactory>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ValueObjectConventions.Apply(configurationBuilder, typeof(IAggregateRoot).Assembly);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcMomentConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        foreach (var contributor in _contributors)
        {
            contributor.Configure(modelBuilder);
        }

        AccessGroupMapping.Apply(modelBuilder);
    }

    private sealed class ContributorModelCacheKeyFactory : IModelCacheKeyFactory
    {
        // Keyed on the runtime type, so the Postgres and SQLite models are cached separately.
        public object Create(DbContext context, bool designTime)
            => (context.GetType(), designTime, (context as AppDbContext)?.ContributorKey);
    }
}
