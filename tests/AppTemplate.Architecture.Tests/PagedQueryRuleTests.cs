using System.Runtime.CompilerServices;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using Shouldly;

namespace AppTemplate.Architecture.Tests;

/// <summary>What every paged query needs beside its handler. <c>list_users</c> stays in every app, so there is always one to check.</summary>
public sealed class PagedQueryRuleTests
{
    // Without it, a page size of a million or a search with a NUL character reaches the database.
    [Fact]
    public void PagedQueries_ValidatorExtendsListInputValidator()
    {
        var queries = PagedQueries();
        queries.ShouldNotBeEmpty();
        var validators = typeof(ActionRegistryOptions).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Select(ValidatedListInput)
            .OfType<Type>()
            .ToHashSet();

        var missing = queries.Where(q => !validators.Contains(q.InputType)).Select(q => q.Name).ToList();

        missing.ShouldBeEmpty($"Paged queries whose input has no validator that extends ListInputValidator: {string.Join(", ", missing)}");
    }

    // A definition is a static field of the handler, and Build() checks it: run it here, not at the first request.
    [Fact]
    public void PagedQueries_DefinitionBuilds()
    {
        var queries = PagedQueries();
        queries.ShouldNotBeEmpty();

        foreach (var query in queries)
        {
            Should.NotThrow(() => RuntimeHelpers.RunClassConstructor(query.HandlerType.TypeHandle), query.Name);
        }
    }

    private static List<ActionDescriptor> PagedQueries()
        => [.. CoverageTests.BuildRegistry().All
            .Where(d => d.OutputType is { IsGenericType: true } output && output.GetGenericTypeDefinition() == typeof(Page<>))];

    private static Type? ValidatedListInput(Type validator)
    {
        for (var b = validator.BaseType; b is not null; b = b.BaseType)
        {
            if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(ListInputValidator<,>))
            {
                return b.GetGenericArguments()[0];
            }
        }

        return null;
    }
}
