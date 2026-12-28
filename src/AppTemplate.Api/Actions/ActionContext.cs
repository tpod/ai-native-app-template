using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Settings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Actions;

/// <summary>A non-blocking note attached to a preview, such as "this visit is after the deadline".</summary>
/// <param name="Code">A stable code; the rule's id when <paramref name="Rule"/> is set.</param>
/// <param name="Rule">The broken soft rule. Execute then needs its id in <c>acknowledgedRules</c> and a <c>reason</c>.</param>
public sealed record PreviewWarning(string Code, string Message, BrokenRule? Rule = null);

/// <summary>
/// Per-call services handed to <c>Load</c>, <c>Apply</c> and <c>Run</c>. One instance per preview, execute or query.
/// </summary>
public sealed class ActionContext
{
    private readonly IReadOnlyList<Guid> _replayIds;
    private readonly List<Guid> _allocatedIds = [];
    private readonly List<PreviewWarning> _warnings = [];
    private readonly List<IAggregateRoot> _dependencies = [];
    private readonly Dictionary<object, HashSet<string>> _withheld = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, HashSet<string>> _whenSaved = new(ReferenceEqualityComparer.Instance);
    private readonly List<ISettingValue> _settingsUsed = [];

    /// <param name="db">The scoped context. Handlers track changes on it; the pipeline decides whether to save.</param>
    /// <param name="time">The clock handlers must use instead of <see cref="DateTimeOffset.UtcNow"/>.</param>
    /// <param name="replayIds">Ids allocated during the preview, handed out again in order on execute so a create gets the same id.</param>
    /// <param name="ct">The request's cancellation token.</param>
    internal ActionContext(AppDbContext db, TimeProvider time, IReadOnlyList<Guid>? replayIds, CancellationToken ct)
    {
        Db = db;
        Time = time;
        _replayIds = replayIds ?? [];
        CancellationToken = ct;
    }

    public AppDbContext Db { get; }

    /// <summary>
    /// The calling user, for rules about them such as "only the owner". Null when the system calls, through
    /// <see cref="ActionRunner"/>. The action's permission is already checked.
    /// </summary>
    public CurrentUser? User { get; internal init; }

    /// <summary>Which records the caller may see. A query over a grouped aggregate filters with <c>VisibleTo(ctx)</c>.</summary>
    /// <remarks>Throws when the pipeline did not set it, instead of allowing everything.</remarks>
    public RecordAccess Access
    {
        get => field ?? throw new InvalidOperationException("The caller's access is not loaded.");
        internal init;
    }

    public TimeProvider Time { get; }

    public CancellationToken CancellationToken { get; }

    /// <summary>Every id handed out by <see cref="NewId"/>, in order.</summary>
    public IReadOnlyList<Guid> AllocatedIds => _allocatedIds;

    public IReadOnlyList<PreviewWarning> Warnings => _warnings;

    /// <summary>Reads runtime settings for this call: <c>await ctx.Settings.Get(WorkOrderSettings.CostLimit, scope)</c>.</summary>
    public SettingReader Settings => field ??= new SettingReader(this);

    /// <summary>
    /// Each setting value this call read, once per setting, scope and moment. <c>EntryId</c> is the stable id of the
    /// value used; it is null only for a declared default read before the startup seed stored it.
    /// </summary>
    public IReadOnlyList<ISettingValue> SettingsUsed => _settingsUsed;

    /// <summary>
    /// Allocates an id for a new entity: the next replayed id when one is left, otherwise <see cref="Guid.CreateVersion7()"/>.
    /// Always use this instead of creating ids directly, so execute reproduces the preview.
    /// </summary>
    public Guid NewId()
    {
        var id = _allocatedIds.Count < _replayIds.Count ? _replayIds[_allocatedIds.Count] : Guid.CreateVersion7();
        _allocatedIds.Add(id);
        return id;
    }

    /// <summary>The aggregates passed to <see cref="DependOn"/>.</summary>
    internal IReadOnlyCollection<IAggregateRoot> Dependencies => _dependencies;

    /// <summary>
    /// Says that the decision holds only while <paramref name="aggregate"/> stays as it was read. When someone changes
    /// it before the save, execute returns <c>preview.stale</c> (<c>concurrent_write</c>). Use it for an aggregate the
    /// action reads and does not change, such as the other administrator who makes a revoke safe.
    /// </summary>
    /// <param name="aggregate">Tracked by <see cref="Db"/>.</param>
    public void DependOn(IAggregateRoot aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        if (Db.Entry(aggregate).State == EntityState.Detached)
        {
            throw new InvalidOperationException("The aggregate is not tracked, so the save could not check it. Load it without AsNoTracking.");
        }

        _dependencies.Add(aggregate);
    }

    /// <summary>What <see cref="Withhold"/> names: the properties of each entity.</summary>
    internal IReadOnlyDictionary<object, HashSet<string>> Withheld => _withheld;

    /// <summary>
    /// Keeps the values of these properties from the caller. The preview and the answer still say that the field changes,
    /// with "withheld" for its values. Use it when the action changes something that its caller may not read, such as
    /// findings that were not sent yet. It covers the changes only: the preview also shows the payload of each raised event,
    /// so that event must not hold the value.
    /// </summary>
    /// <param name="entity">Tracked by <see cref="Db"/>.</param>
    /// <param name="properties">Names of its properties, by <c>nameof</c>.</param>
    public void Withhold(object entity, params IReadOnlyList<string> properties)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(properties);
        foreach (var property in properties)
        {
            Db.Entry(entity).Metadata.GetProperty(property); // throws for a name the model does not have
        }

        if (!_withheld.TryGetValue(entity, out var names))
        {
            _withheld[entity] = names = [];
        }

        names.UnionWith(properties);
    }

    /// <summary>What <see cref="ShowWhenSaved"/> names: the properties of each entity.</summary>
    internal IReadOnlyDictionary<object, HashSet<string>> ShownWhenSaved => _whenSaved;

    /// <summary>Shows the new value of this property as "when saved", for this entity only: <see cref="WhenSavedAttribute"/> does it for all.</summary>
    internal void ShowWhenSaved(object entity, string property)
    {
        if (!_whenSaved.TryGetValue(entity, out var names))
        {
            _whenSaved[entity] = names = [];
        }

        names.Add(property);
    }

    /// <summary>The services of this call, for the parts of the context that need more than the database. Set by the pipeline.</summary>
    internal IServiceProvider? Services { get; init; }

    /// <summary>The planned run that this call executes, so that it does not cancel or replace itself. Null for every other call.</summary>
    internal Guid? ScheduledRunId { get; init; }

    internal RunPlanner Planner => field ??= new RunPlanner(this, Services ?? throw new InvalidOperationException("Only an action that the pipeline runs can plan another."));

    /// <summary>
    /// Plans an action for a later time, saved together with this change or not at all. Call it in <c>Apply</c>, after
    /// the domain method succeeded. The preview shows the plan, so whoever confirms this action confirms the run too.
    /// </summary>
    /// <param name="subject">
    /// The tracked record the run is about. It raises the event and gets the new version, and who may see it may see the
    /// run. The planned action may change another record.
    /// </param>
    /// <param name="input">The input record of an action with <c>[Schedulable]</c>. It is validated now and again when it runs.</param>
    /// <exception cref="InvalidOperationException">The plan or the input is wrong: a programming error.</exception>
    public Task Schedule(IAggregateRoot subject, object input, RunPlan plan) => Planner.PlanAsync(subject, input, plan);

    /// <summary>
    /// Cancels the open runs of a tracked record, for when the reason for them is gone. Nothing happens when there are none.
    /// </summary>
    /// <param name="purpose">Only the run for this purpose; null cancels all of them.</param>
    public Task CancelRuns(IAggregateRoot subject, string? purpose = null) => Planner.CancelAsync(subject, purpose);

    internal void AddSettingUsed(ISettingValue value) => _settingsUsed.Add(value);

    /// <summary>Records a warning shown with the preview. It does not stop the action.</summary>
    public void Warn(string code, string message) => _warnings.Add(new PreviewWarning(code, message));
}
