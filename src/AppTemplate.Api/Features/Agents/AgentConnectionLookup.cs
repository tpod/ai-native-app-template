using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Agents;

/// <summary>What the actions on agent connections share.</summary>
internal static class AgentConnectionLookup
{
    /// <summary>Whoever may manage users may stop anyone's agent, but not change what it may do.</summary>
    private const string ManageUsers = "users.manage";

    /// <exception cref="InvalidOperationException">The system calls. An agent works for a user, so there must be one.</exception>
    public static CurrentUser OwnerOf(ActionContext ctx)
        => ctx.User ?? throw new InvalidOperationException("An agent connection belongs to a user, so the system cannot manage one.");

    /// <summary>The caller's own connection, tracked; null when it is another user's, disconnected or unknown.</summary>
    public static Task<AgentConnection?> FindOwn(Guid connectionId, ActionContext ctx)
    {
        var id = AgentConnectionId.From(connectionId);
        var userId = OwnerOf(ctx).Id;
        return ctx.Db.AgentConnections.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId && !c.IsDisconnected, ctx.CancellationToken);
    }

    /// <summary>A connection the caller may disconnect, tracked: their own, or anyone's when they manage users.</summary>
    public static Task<AgentConnection?> FindToDisconnect(Guid connectionId, ActionContext ctx)
    {
        if (!OwnerOf(ctx).Can(ManageUsers))
        {
            return FindOwn(connectionId, ctx);
        }

        var id = AgentConnectionId.From(connectionId);
        return ctx.Db.AgentConnections.FirstOrDefaultAsync(c => c.Id == id && !c.IsDisconnected, ctx.CancellationToken);
    }

    /// <summary>The day it is now in the app's time zone.</summary>
    public static DateOnly Today(ActionContext ctx, SettingsOptions options) => CalendarDays.Today(ctx.Time.GetUtcNow(), options.Zone);
}
