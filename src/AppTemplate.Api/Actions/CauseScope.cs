namespace AppTemplate.Api.Actions;

/// <summary>
/// The cause of the code running now, for <see cref="ActionRunner"/>. The outbox opens a scope around each delivery,
/// so a handler's change records the event that caused it without any code. An <see cref="AsyncLocal{T}"/> reaches
/// singleton handlers and handlers that open their own DI scope, which a scoped service would not.
/// </summary>
internal static class CauseScope
{
    private static readonly AsyncLocal<Cause?> Ambient = new();

    /// <summary>The cause of the delivery running on this flow, or null outside one.</summary>
    public static Cause? Current => Ambient.Value;

    /// <summary>Sets <paramref name="cause"/> until the result is disposed, then restores the one before.</summary>
    public static IDisposable Enter(Cause cause)
    {
        var previous = Ambient.Value;
        Ambient.Value = cause;
        return new Exit(previous);
    }

    private sealed class Exit(Cause? previous) : IDisposable
    {
        public void Dispose() => Ambient.Value = previous;
    }
}
