using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Scheduling;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>Every declared schedule group, and every action that can be planned.</summary>
public sealed partial class ScheduleCatalog
{
    private readonly Dictionary<string, ScheduleGroup> _groups;
    private readonly Dictionary<Type, SchedulableAction> _byInput;
    private readonly Dictionary<string, SchedulableAction> _byStoredName = new(StringComparer.Ordinal);

    /// <exception cref="InvalidOperationException">A group is declared wrongly; the message names each problem.</exception>
    public ScheduleCatalog(ActionRegistry registry, SettingCatalog settings, IOptions<ScheduleCatalogOptions> options)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(options);

        var groups = options.Value.Declared();
        var problems = Problems(groups, settings).ToList();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"Schedule groups are declared wrongly: {string.Join(" ", problems)}");
        }

        Groups = groups;
        _groups = groups.ToDictionary(g => g.Name, StringComparer.Ordinal);
        Actions = [.. registry.All.Where(a => a.Schedulable is not null)
            .Select(a => new SchedulableAction(a, a.Schedulable!.Version, a.UpgradeInput))];
        _byInput = Actions.ToDictionary(a => a.Action.InputType);
        foreach (var action in Actions)
        {
            foreach (var name in (string[])[action.Action.Name, .. action.Action.Schedulable!.FormerNames])
            {
                _byStoredName.Add(name, action);
            }
        }
    }

    /// <summary>In name order.</summary>
    public IReadOnlyList<ScheduleGroup> Groups { get; }

    /// <summary>In name order.</summary>
    public IReadOnlyList<SchedulableAction> Actions { get; }

    public ScheduleGroup? FindGroup(string name) => _groups.GetValueOrDefault(name);

    /// <summary>The action that takes this input; the registry makes sure that there is at most one.</summary>
    public SchedulableAction? FindByInput(Type inputType) => _byInput.GetValueOrDefault(inputType);

    /// <summary>The action a stored run names, also by a name it had before.</summary>
    public SchedulableAction? FindByStoredName(string name) => _byStoredName.GetValueOrDefault(name);

    /// <summary>The call a stored run makes with this build, its input upgraded step by step, or why there is none.</summary>
    public OneOf<(ActionDescriptor Action, JsonObject Input), string> Resolve(ScheduledRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (ObstacleOf(run.Action, run.InputVersion, run.Group) is { } obstacle)
        {
            return obstacle;
        }

        var action = _byStoredName[run.Action];
        var input = JsonNode.Parse(run.Input)!.AsObject();
        for (var version = run.InputVersion; version < action.Version; version++)
        {
            input = action.Upgrade!(version, input);
        }

        return (action.Action, input);
    }

    /// <summary>Why this build cannot run a stored run with these values, or null when it can.</summary>
    public string? ObstacleOf(string action, int inputVersion, string group)
    {
        if (FindByStoredName(action) is not { } known)
        {
            return $"There is no action '{action}' that can be planned.";
        }

        if (inputVersion > known.Version)
        {
            return $"Its input has version {inputVersion}, and '{known.Action.Name}' knows versions up to {known.Version}.";
        }

        return FindGroup(group) is null ? $"There is no schedule group '{group}'." : null;
    }

    private static IEnumerable<string> Problems(IReadOnlyList<ScheduleGroup> groups, SettingCatalog settings)
    {
        foreach (var same in groups.GroupBy(g => g.Name, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            yield return $"'{same.Key}' is declared {same.Count()} times; a name is unique.";
        }

        foreach (var group in groups)
        {
            if (!NamePattern().IsMatch(group.Name))
            {
                yield return $"'{group.Name}' must match ^[a-z0-9-]+$.";
            }

            foreach (var limit in (Domain.Common.Settings.Setting<int>?[])[group.PerHour, group.PerDay])
            {
                if (limit is null)
                {
                    continue;
                }

                // A limit of 0 would be a stop that nobody sees as one.
                if (limit.Min is not { Value: >= 1 })
                {
                    yield return $"The setting '{limit.Name}' of '{group.Name}' needs a smallest value of at least 1.";
                }

                if (!ReferenceEquals(settings.Find(limit.Name), limit))
                {
                    yield return $"The setting '{limit.Name}' of '{group.Name}' is not a declared setting.";
                }
            }
        }
    }

    [GeneratedRegex(@"^[a-z0-9-]+\z")]
    private static partial Regex NamePattern();
}
