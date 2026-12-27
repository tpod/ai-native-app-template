namespace AppTemplate.Domain.Common;

/// <summary>
/// What a business rule or a setting is about, to filter the two catalogues. Declared once as a <c>static readonly</c>
/// field in <c>&lt;Aggregate&gt;Topics.cs</c>, a class of its own: rules and settings both read it, and two classes that
/// read each other's static fields start with nulls.
/// </summary>
/// <remarks>A topic never decides access, so moving a rule or setting to another topic changes nobody's rights.</remarks>
/// <param name="Id">Stable, lowercase with underscores, e.g. <c>users</c>.</param>
/// <param name="Label">What a person reads.</param>
public sealed record Topic(string Id, string Label);
