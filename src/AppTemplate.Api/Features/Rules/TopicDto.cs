using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Features.Rules;

/// <summary>What a rule or a setting is about. Filter with <paramref name="Id"/>.</summary>
public sealed record TopicDto(string Id, string Label)
{
    public static TopicDto From(Topic topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return new(topic.Id, topic.Label);
    }
}
