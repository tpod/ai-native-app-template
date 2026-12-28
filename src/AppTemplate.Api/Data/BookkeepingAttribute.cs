namespace AppTemplate.Api.Data;

/// <summary>
/// Marks a property the framework keeps for itself, such as a retry count. It never appears in a preview or an answer,
/// and it does not make a confirmed preview stale.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class BookkeepingAttribute : Attribute;
