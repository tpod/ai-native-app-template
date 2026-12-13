namespace AppTemplate.Domain.Common;

/// <summary>
/// A domain event that webhooks may receive. Its payload leaves the app, so mark an event only when every receiver
/// may see all of it. An event without this marker is never offered or sent, not even to a <c>*</c> webhook;
/// handlers and publishers still get it.
/// </summary>
public interface IWebhookEvent : IDomainEvent;
