namespace AppTemplate.Api.Actions;

/// <summary>
/// The cause of the code running now, for <see cref="ActionRunner"/>. The outbox opens a scope around each delivery,
/// so a handler's change records the event that caused it without any code. An <see cref="AsyncLocal{T}"/> reaches
/// singleton handlers and handlers that open their own DI scope, which a scoped service would not.
/// </summary>
internal static class CauseScope
{
    // A holder rather than the cause itself: work started inside a delivery copies the AsyncLocal, and clearing the
    // shared holder when the delivery ends makes that copy see no cause, so a change made later throws instead of
    // being blamed on the event.
    private static readonly AsyncLocal<Holder?> Ambient = new();

    /// <summary>The cause of the delivery running on this flow, or null outside one.</summary>
    public static Cause? Current => Ambient.Value?.Cause;

    /// <summary>Sets <paramref name="cause"/> until the result is disposed, then restores the one before.</summary>
    public static IDisposable Enter(Cause cause)
    {
        var previous = Ambient.Value;
        var holder = new Holder { Cause = cause };
        Ambient.Value = holder;
        return new Exit(holder, previous);
    }

    private sealed class Holder
    {
        public Cause? Cause { get; set; }
    }

    private sealed class Exit(Holder holder, Holder? previous) : IDisposable
    {
        public void Dispose()
        {
            holder.Cause = null;
            Ambient.Value = previous;
        }
    }
}
