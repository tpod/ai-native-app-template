namespace AppTemplate.Api.Actions;

/// <summary>How long background work waits before it tries again.</summary>
internal static class RetryBackoff
{
    /// <summary>The wait after failure number <paramref name="failures"/>: the first wait, doubling, capped.</summary>
    public static TimeSpan After(int failures, TimeSpan first, TimeSpan cap)
    {
        var exponent = Math.Clamp(failures - 1, 0, 30);
        var ticks = first.Ticks * Math.Pow(2, exponent);
        return ticks >= cap.Ticks ? cap : TimeSpan.FromTicks((long)ticks);
    }
}
