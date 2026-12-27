using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Settings;

/// <summary>
/// The scopes of one specific setting level, such as the buildings of the <c>building</c> level. Register it with
/// <c>services.AddSettingLevel&lt;T&gt;()</c>. Every setting action and query that takes a scope asks it.
/// </summary>
public interface ISettingLevelScope
{
    SettingLevel Level { get; }

    /// <summary>
    /// Whether the scope exists and the caller may see it. Answer false both for a missing scope and for one the caller
    /// may not see (filter a grouped scope with <c>.VisibleTo(ctx)</c>; see <c>skill:add-access-groups</c>), so the error
    /// reveals nothing.
    /// </summary>
    Task<bool> IsVisible(Guid scopeId, ActionContext ctx);

    /// <summary>
    /// Whether the caller may change the own values of this scope, besides holding the setting's permission. Asked only for
    /// a visible scope, by the actions and by list_settings; never when the system calls. Seeing a scope is often not
    /// enough: all staff may see a building, while only its own officers change its values.
    /// </summary>
    Task<bool> MayChange(Guid scopeId, ActionContext ctx);
}
