namespace AppTemplate.Domain.Common;

/// <summary>
/// The permission needed to read this aggregate through a query that reaches every type, such as <c>get_history</c>.
/// Required on every aggregate root; a root without it is readable by administrators only.
/// </summary>
/// <param name="permission"><c>&lt;area&gt;.&lt;verb&gt;</c>, e.g. <c>projects.read</c>.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ReadPermissionAttribute(string permission) : Attribute
{
    public string Permission { get; } = permission;
}
