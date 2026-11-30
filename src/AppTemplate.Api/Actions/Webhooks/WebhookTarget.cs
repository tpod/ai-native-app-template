using AppTemplate.Domain.Webhooks;

namespace AppTemplate.Api.Actions.Webhooks;

/// <summary>An active webhook as fan-out sees it: its subscriber key and the events it receives.</summary>
public sealed record WebhookTarget(string Key, EventFilter Filter);
