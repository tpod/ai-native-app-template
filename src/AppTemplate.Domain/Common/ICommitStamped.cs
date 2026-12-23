namespace AppTemplate.Domain.Common;

/// <summary>
/// An entity that records the moment its change committed. The action pipeline calls <see cref="StampCommit"/> on each
/// added one after the change set is read and hashed, so a preview and its execute agree although they run at different
/// moments, and the change set never shows <see cref="RecordedAt"/>.
/// </summary>
public interface ICommitStamped
{
    /// <summary>When the change committed; null until then.</summary>
    DateTimeOffset? RecordedAt { get; }

    void StampCommit(DateTimeOffset at);
}
