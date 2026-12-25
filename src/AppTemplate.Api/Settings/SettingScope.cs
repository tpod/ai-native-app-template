using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Settings;

/// <summary>One scope of a specific level, such as one project for the <c>project</c> level.</summary>
public sealed record SettingScope(SettingLevel Level, Guid Id);
