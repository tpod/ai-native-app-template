using OneOf;

namespace AppTemplate.Domain.Common;

/// <summary>The check that every value object of plain text shares: not empty, not too long, and storable.</summary>
public static class PlainText
{
    /// <param name="code">The prefix of the error codes, such as <c>building_name</c>.</param>
    /// <param name="name">What a person calls the text: "Building name".</param>
    /// <returns>The text without spaces around it.</returns>
    public static OneOf<string, ValidationError> Check(string? raw, string code, string name, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(name);
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return new ValidationError($"{code}.empty", $"{name} is empty.", "Provide a text that is not blank.");
        }

        if (trimmed.Length > maxLength)
        {
            return new ValidationError(
                $"{code}.too_long", $"{name} is {trimmed.Length} characters; the maximum is {maxLength}.", $"Shorten it to at most {maxLength} characters.");
        }

        // Postgres cannot store it.
        if (trimmed.Contains('\0'))
        {
            return new ValidationError($"{code}.invalid_character", $"{name} contains a NUL character.", "Remove the NUL character (U+0000).");
        }

        return trimmed;
    }
}
