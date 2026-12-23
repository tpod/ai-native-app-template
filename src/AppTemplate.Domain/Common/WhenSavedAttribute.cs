namespace AppTemplate.Domain.Common;

/// <summary>
/// Marks a property that a domain method sets to the moment of the change, such as <c>WithdrawnAt</c>. A preview and its
/// execute run at different moments, so the change set shows the new value as "when saved" instead of a time; otherwise
/// every execute would differ from its preview. The value before the change is shown as it is.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class WhenSavedAttribute : Attribute
{
    /// <summary>What the change set shows as the new value.</summary>
    public const string Text = "when saved";
}
