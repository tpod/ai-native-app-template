using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <summary>
/// Plays another writer that commits after an execute has made its checks and before it saves. Add it to
/// <see cref="ApiFactory.Interceptors"/>, then <see cref="Run"/> the write to happen once, before the next save.
/// </summary>
public sealed class BeforeNextSave : SaveChangesInterceptor
{
    private Action? _write;

    /// <summary>Whether the last write given to <see cref="Run"/> has happened.</summary>
    public bool HasRun { get; private set; }

    public void Run(Action write)
    {
        HasRun = false;
        _write = write;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (_write is { } write)
        {
            _write = null;
            write();
            HasRun = true;
        }

        return ValueTask.FromResult(result);
    }
}
