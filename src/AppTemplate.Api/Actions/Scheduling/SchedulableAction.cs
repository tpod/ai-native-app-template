using System.Text.Json.Nodes;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>An action that can be planned, from <see cref="SchedulableAttribute"/>.</summary>
/// <param name="Version">The version of the input as the code has it now.</param>
/// <param name="Upgrade">One step up from the given version; null when the version is 1.</param>
public sealed record SchedulableAction(ActionDescriptor Action, int Version, Func<int, JsonObject, JsonObject>? Upgrade);
