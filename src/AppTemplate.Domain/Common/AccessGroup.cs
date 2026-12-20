using System.Text.RegularExpressions;
using OneOf;

namespace AppTemplate.Domain.Common;

/// <summary>Names who may see a record, as <c>kind:id</c>, for example <c>team:42</c>. The app decides which users belong to it.</summary>
public sealed partial record AccessGroup : IValueObject<AccessGroup, string>
{
    public const int MaxLength = 100;

    private AccessGroup(string value) => Value = value;

    public string Value { get; }

    public static OneOf<AccessGroup, ValidationError> Create(string? raw)
        => raw is { Length: <= MaxLength } && Pattern().IsMatch(raw)
            ? new AccessGroup(raw)
            : new ValidationError(
                "access_group.malformed",
                "The access group is not of the form kind:id.",
                $"Use lowercase letters or underscores, a colon, then letters, digits or hyphens, e.g. team:42; at most {MaxLength} characters.");

    public static AccessGroup FromTrusted(string value) => new(value);

    [GeneratedRegex(@"^[a-z_]+:[A-Za-z0-9-]+\z")]
    private static partial Regex Pattern();
}
