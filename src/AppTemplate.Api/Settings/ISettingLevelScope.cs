using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Settings;

/// <summary>
/// The scopes of one specific setting level, such as the projects of the <c>project</c> level. Register it with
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
}
