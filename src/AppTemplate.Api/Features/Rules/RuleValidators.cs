using System.Linq.Expressions;
using AppTemplate.Api.Actions.Validation;
using FluentValidation;
using FluentValidation.Results;

namespace AppTemplate.Api.Features.Rules;

public sealed class ListRulesInputValidator : AbstractValidator<ListRulesInput>
{
    public ListRulesInputValidator(TopicCatalog topics) => TopicRules.AddTopicRule(this, x => x.Topic, topics);
}

/// <summary>The rule for a topic filter, shared by the two catalogues.</summary>
internal static class TopicRules
{
    /// <summary>An unknown topic is an error that names the topics: an empty list would hide a typing mistake.</summary>
    /// <remarks>It reads <paramref name="topics"/> only while validating; see <see cref="TopicCatalog"/>.</remarks>
    public static void AddTopicRule<T>(AbstractValidator<T> validator, Expression<Func<T, string?>> topic, TopicCatalog topics)
        => validator.RuleFor(topic).Custom((id, context) =>
        {
            if (id is null || topics.All.Any(t => t.Id == id))
            {
                return;
            }

            context.AddFailure(new ValidationFailure(context.PropertyPath, $"There is no topic '{id}'.")
            {
                ErrorCode = "topic.unknown",
                CustomState = new SuggestionState($"Use one of these topics: {string.Join(", ", topics.All.Select(t => t.Id))}."),
            });
        });
}
