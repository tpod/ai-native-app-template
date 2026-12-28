using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace AppTemplate.Architecture.Tests;

/// <summary>
/// Conditions for the guards that need something to check. Each guard asserts its collection is non-empty, so with no
/// aggregate, action or case-insensitive text (after <c>skill:remove-example</c>) it would fail; these conditions skip it instead and
/// re-enable it automatically as soon as the first one exists.
/// </summary>
/// <remarks>
/// The aggregate and action conditions are plain reflection scans, independent of the code under test: the action condition never builds the registry,
/// so a broken registry still fails the guards' non-empty asserts.
/// </remarks>
public static class GuardConditions
{
    public const string NoAggregateReason = "No aggregate in the Domain yet; re-enables automatically when one exists.";

    public const string NoActionReason = "No [Action] or [Query] in the Api yet; re-enables automatically when one exists.";

    public const string NoCaseInsensitiveTextReason = "No case-insensitive text in the model yet; re-enables automatically when some exists.";

    /// <summary>True when the Postgres model has an <c>IsCaseInsensitive()</c> property.</summary>
    public static bool ModelHasCaseInsensitiveText { get; } = HasCaseInsensitiveText();

    /// <summary>True when the Domain assembly contains a concrete subclass of <see cref="AggregateRoot{TId}"/>.</summary>
    public static bool DomainHasAggregate { get; } =
        typeof(Entity<>).Assembly.GetTypes().Any(t => t is { IsClass: true, IsAbstract: false } && DerivesFrom(t, typeof(AggregateRoot<>)));

    /// <summary>True when the Api assembly contains a type marked <see cref="ActionAttribute"/> or <see cref="QueryAttribute"/>.</summary>
    public static bool ApiHasActions { get; } =
        typeof(ActionRegistryOptions).Assembly.GetTypes().Any(t =>
            t.IsDefined(typeof(ActionAttribute), inherit: false) || t.IsDefined(typeof(QueryAttribute), inherit: false));

    public const string NoRuleReason = "No business rule in the Domain yet; re-enables automatically when one exists.";

    /// <summary>True when a Domain class declares a business rule as a static field.</summary>
    public static bool DomainHasRules { get; } = BusinessRuleTests.DeclaredRules(typeof(Entity<>).Assembly).Count > 0;

    public const string NoSettingReason = "No setting in the Domain yet; re-enables automatically when one exists.";

    /// <summary>True when a Domain class declares a setting as a static field.</summary>
    public static bool DomainHasSettings { get; } = SettingDeclarations.In(typeof(Entity<>).Assembly).Count > 0;

    public const string NoSchedulableReason = "No [Schedulable] action in the Api yet; re-enables automatically when one exists.";

    /// <summary>True when the Api assembly contains an action marked <see cref="SchedulableAttribute"/>.</summary>
    public static bool ApiHasSchedulableActions { get; } =
        typeof(ActionRegistryOptions).Assembly.GetTypes().Any(t => t.IsDefined(typeof(SchedulableAttribute), inherit: false));

    private static bool HasCaseInsensitiveText()
    {
        // Builds the model only; no connection is opened.
        var options = new DbContextOptionsBuilder<PostgresAppDbContext>().UseNpgsql("Host=localhost;Database=model_only").Options;
        using var context = new PostgresAppDbContext(options, []);
        return context.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .SelectMany(e => e.GetProperties())
            .Any(p => p.FindAnnotation(CaseInsensitiveText.Annotation)?.Value is true);
    }

    private static bool DerivesFrom(Type type, Type openGeneric)
    {
        for (var b = type.BaseType; b is not null; b = b.BaseType)
        {
            if (b.IsGenericType && b.GetGenericTypeDefinition() == openGeneric)
            {
                return true;
            }
        }

        return false;
    }
}
