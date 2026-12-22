using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Data;

/// <summary>Text search for lists: a plain "contains" that ignores case, as the database defines it.</summary>
public static class TextSearch
{
    /// <summary>Rows where at least one of the fields contains the text, ignoring case. <c>%</c> and <c>_</c> are ordinary characters.</summary>
    /// <param name="fields">Text columns: a <c>string</c>, or a value object stored as one.</param>
    /// <remarks>
    /// It reads every row of <paramref name="source"/>. SQLite, and a Postgres database with the <c>C</c> locale, ignore the case of
    /// ASCII letters only, so test other letters on Postgres.
    /// </remarks>
    public static IQueryable<T> WhereContains<T>(this IQueryable<T> source, string text, IReadOnlyList<Expression<Func<T, object>>> fields)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(fields);
        if (fields.Count == 0)
        {
            throw new ArgumentException("Name at least one field to search.", nameof(fields));
        }

        // The database lowers the text as well as the column. .NET lowers some letters differently (such as the Turkish
        // capital I with a dot), and a text would then not match itself. EF.Parameter keeps EF from lowering it in .NET.
        Expression<Func<string>> lowered = () => EF.Parameter(text).ToLower();
        var row = Expression.Parameter(typeof(T), "row");
        var anyField = fields
            .Select(f => Contains(ParameterReplacer.Replace(f, row), lowered.Body))
            .Aggregate(Expression.OrElse);
        return source.Where(Expression.Lambda<Func<T, bool>>(anyField, row));
    }

    /// <summary>
    /// <c>((string)(object)field).ToLower().Contains(text)</c>. EF cannot translate <c>field.Value</c> of a value object,
    /// so the field is cast. The cast turns <c>citext</c> into plain text, which is why both sides are lowered.
    /// </summary>
    private static Expression Contains(Expression field, Expression text)
    {
        var asText = Expression.Convert(Expression.Convert(field, typeof(object)), typeof(string));
        var lowered = Expression.Call(asText, nameof(string.ToLower), typeArguments: null);
        return Expression.Call(lowered, nameof(string.Contains), typeArguments: null, text);
    }
}

/// <summary>Puts the body of one lambda inside another.</summary>
internal sealed class ParameterReplacer(ParameterExpression parameter, Expression replacement) : ExpressionVisitor
{
    /// <summary>The lambda's body with <paramref name="argument"/> as its parameter.</summary>
    public static Expression Replace(LambdaExpression lambda, Expression argument)
        => Unboxed(new ParameterReplacer(lambda.Parameters[0], argument).Visit(lambda.Body));

    protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? replacement : base.VisitParameter(node);

    /// <summary>Drops the conversion to <c>object</c> that the compiler adds around a struct in a <c>Func&lt;T, object&gt;</c>.</summary>
    private static Expression Unboxed(Expression body)
        => body is UnaryExpression { NodeType: ExpressionType.Convert } convert && convert.Type == typeof(object) ? convert.Operand : body;
}
