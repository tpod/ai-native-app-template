using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;

namespace AppTemplate.Api.Features.Settings;

/// <summary>
/// What a change of one setting affects, as one sentence in the preview's summary, such as "3 active projects already
/// have more than 8 open tasks." Register it with <c>services.AddSettingImpact&lt;T&gt;()</c>. The summary is not bound by
/// the preview token, so a count that moves by one does not make the preview stale.
/// </summary>
public interface ISettingImpact
{
    string SettingName { get; }

    /// <param name="currentText">The value in force now for the scope, as canonical text.</param>
    /// <param name="proposedText">The new value as canonical text, already inside the range.</param>
    /// <param name="scope">The scope being changed; null for the standard level.</param>
    /// <returns>One sentence, or null when nothing is affected.</returns>
    Task<string?> Describe(string currentText, string proposedText, SettingScope? scope, ActionContext ctx);
}
