using AppTemplate.Api.Actions.Validation;
using AppTemplate.Api.Features.Rules;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using FluentValidation;
using FluentValidation.Results;

namespace AppTemplate.Api.Features.Settings;

// AddActions registers every public validator in this assembly; the pipeline runs it before Load or Run.

public sealed class ChangeSettingInputValidator : AbstractValidator<ChangeSettingInput>
{
    public ChangeSettingInputValidator(SettingCatalog catalog)
    {
        RuleFor(x => x.Name).NotEmpty().WithSuggestion(SettingSuggestions.Name);
        RuleFor(x => x.Value).NotNull().WithSuggestion("Give the new value as text, such as \"10\".");
        RuleFor(x => x.Value).Custom((value, context) => SettingValueRules.CheckFormat(catalog, context.InstanceToValidate.Name, value, context))
            .When(x => x.Value is not null);
        SettingValueRules.AddScopeRules(this);
    }
}

public sealed class ResetSettingInputValidator : AbstractValidator<ResetSettingInput>
{
    public ResetSettingInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithSuggestion(SettingSuggestions.Name);
        RuleFor(x => x.Level)
            .Must(level => level != SettingLevel.Standard.Name)
            .WithErrorCode("setting.reset_standard")
            .WithMessage("The standard level always holds a value and cannot be reset.")
            .WithSuggestion("Use change_setting to give the standard level a new value.");
        When(x => x.Level != SettingLevel.Standard.Name, () => SettingValueRules.AddScopeRules(this));
    }
}

public sealed class WithdrawSettingChangeInputValidator : AbstractValidator<WithdrawSettingChangeInput>
{
    public WithdrawSettingChangeInputValidator()
    {
        RuleFor(x => x.SettingId).NotEmpty().WithErrorCode("setting.id_required")
            .WithSuggestion("Give the settingId that get_setting or list_settings shows.");
        RuleFor(x => x.EntryId).NotEmpty().WithErrorCode("setting.id_required")
            .WithSuggestion("Give the id of a planned change from the setting's entries in get_setting.");
    }
}

public sealed class ListSettingsInputValidator : AbstractValidator<ListSettingsInput>
{
    public ListSettingsInputValidator(TopicCatalog topics)
    {
        TopicRules.AddTopicRule(this, x => x.Topic, topics);
        RuleFor(x => x.Search).MaximumLength(200).WithErrorCode("setting.search_too_long")
            .WithSuggestion("Search with at most 200 characters, such as part of a setting's label.");
    }
}

public sealed class GetSettingInputValidator : AbstractValidator<GetSettingInput>
{
    public GetSettingInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithSuggestion(SettingSuggestions.Name);
        SettingValueRules.AddScopeRules(this);
    }
}

/// <summary>Rules the setting inputs share.</summary>
internal static class SettingValueRules
{
    /// <summary>A value written the way the setting's type expects; the range is the action's own check.</summary>
    public static void CheckFormat<T>(SettingCatalog catalog, string? name, string value, ValidationContext<T> context)
    {
        if (name is null || catalog.Find(name) is not { } setting
            || !setting.Normalize(value).TryPickT1(out var error, out _) || error.Code != "setting.value_invalid")
        {
            return;
        }

        context.AddFailure(new ValidationFailure(context.PropertyPath, error.Message)
        {
            ErrorCode = error.Code,
            CustomState = new SuggestionState(error.Suggestion),
        });
    }

    /// <summary>The standard level has no scope; every other level needs one.</summary>
    public static void AddScopeRules<T>(AbstractValidator<T> validator) where T : ISettingScopeInput
    {
        validator.RuleFor(x => x.ScopeId)
            .Must(id => id is null)
            .When(x => IsStandard(x.Level))
            .WithErrorCode("setting.scope_unexpected")
            .WithMessage("The standard level has no scope.")
            .WithSuggestion("Leave scopeId out for the standard level, or give the level that the scope belongs to.");
        validator.RuleFor(x => x.ScopeId)
            .Must(id => id is { } given && given != Guid.Empty)
            .When(x => !IsStandard(x.Level))
            .WithErrorCode("setting.scope_required")
            .WithMessage("This level needs the id of its scope.")
            .WithSuggestion("Give the id of the scope this level's value is for, such as a project id.");
    }

    private static bool IsStandard(string? level) => string.IsNullOrEmpty(level) || level == SettingLevel.Standard.Name;
}

/// <summary>An input that names a setting level and, for a specific level, its scope.</summary>
public interface ISettingScopeInput
{
    string? Level { get; }

    Guid? ScopeId { get; }
}

internal static class SettingSuggestions
{
    public const string Name = "Use a setting name from list_settings, such as project.open_task_limit.";
}
