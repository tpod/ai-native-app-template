using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Features.Rules;

[Error("rule.subject_not_found", ErrorKind.NotFound, "Nothing to check the rules for")]
public sealed record RuleSubjectNotFound(string AggregateType, Guid AggregateId) : AppError
{
    public override string Message => $"No {AggregateType} exists with id '{AggregateId}'.";
    public override string Suggestion => $"Check the id; the list query for {AggregateType} shows existing ids.";
    public override object? Details => new { aggregateType = AggregateType, aggregateId = AggregateId };
}
