using System.Text.Json.Nodes;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>Implemented by a <c>[Schedulable]</c> action whose input version is above 1.</summary>
public interface IUpgradesInput
{
    /// <summary>Turns the stored input of <paramref name="fromVersion"/> into the next version. Called once per step.</summary>
    static abstract JsonObject UpgradeInput(int fromVersion, JsonObject input);
}
