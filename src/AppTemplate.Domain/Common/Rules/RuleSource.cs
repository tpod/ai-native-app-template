namespace AppTemplate.Domain.Common.Rules;

/// <param name="Reference">How a person would cite it, e.g. a paragraph, a case number or the date of a decision.</param>
/// <param name="Link">Where to read it. Required unless the type is <see cref="SourceType.Contract"/> or <see cref="SourceType.InternalDecision"/>.</param>
/// <param name="Establishes">
/// What this source supports, so an internal number is never mistaken for law: "the number 3" for the internal decision,
/// "contact only to a reasonable extent" for the regulation behind it.
/// </param>
public sealed record RuleSource(SourceType Type, string Reference, Uri? Link, SourceWeight Weight, string Establishes);
