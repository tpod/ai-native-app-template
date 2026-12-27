using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Settings;

/// <summary>One scope of a specific level, such as one building for the <c>building</c> level.</summary>
public sealed record SettingScope(SettingLevel Level, Guid Id);
