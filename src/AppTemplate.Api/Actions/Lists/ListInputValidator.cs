using System.Linq.Expressions;
using System.Text.Json;
using AppTemplate.Api.Actions.Validation;
using FluentValidation;

namespace AppTemplate.Api.Actions.Lists;

/// <summary>The rules every paged list shares. The validator of its input derives from this one and names its filters.</summary>
public abstract class ListInputValidator<TInput, TSort> : AbstractValidator<TInput>
    where TInput : IListInput<TSort>
    where TSort : struct, Enum
{
    protected ListInputValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, ListLimits.MaxPage)
            .WithErrorCode("list.page_out_of_range")
            .WithSuggestion("Use a page from 1; total and pageSize say how many there are.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, ListLimits.MaxPageSize)
            .WithErrorCode("list.page_size_out_of_range")
            .WithSuggestion($"Use a pageSize from 1 to {ListLimits.MaxPageSize}, or omit it for {ListLimits.DefaultPageSize}.");
        RuleFor(x => x.Search).Must(search => search is null || search.Trim().Length <= ListLimits.MaxSearchLength)
            .WithMessage($"'Search' must be at most {ListLimits.MaxSearchLength} characters.")
            .WithErrorCode("list.search_too_long")
            .WithSuggestion($"Search for at most {ListLimits.MaxSearchLength} characters.");

        // Postgres text cannot hold it, so the query would fail.
        RuleFor(x => x.Search).Must(search => search is null || !search.Contains('\0', StringComparison.Ordinal))
            .WithMessage("'Search' must not contain the NUL character.")
            .WithErrorCode("list.search_invalid_character")
            .WithSuggestion("Remove the NUL character (U+0000).");
        RuleFor(x => x.Sort).IsInEnum().WithSuggestion(Options<TSort>());
    }

    /// <summary>Every value of a filter must be a member of its enum. The suggestion names them in snake_case.</summary>
    protected void Filter<TValue>(Expression<Func<TInput, IReadOnlyList<TValue>?>> values) where TValue : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(values);

        RuleForEach(Expression.Lambda<Func<TInput, IEnumerable<TValue>>>(values.Body, values.Parameters))
            .IsInEnum()
            .WithSuggestion(Options<TValue>());
    }

    private static string Options<TValue>() where TValue : struct, Enum
        => $"Use one of: {string.Join(", ", Enum.GetNames<TValue>().Select(JsonNamingPolicy.SnakeCaseLower.ConvertName))}.";
}
