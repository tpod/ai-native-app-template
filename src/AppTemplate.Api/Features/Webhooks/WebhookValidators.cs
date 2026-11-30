using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Domain.Webhooks;
using FluentValidation;

namespace AppTemplate.Api.Features.Webhooks;

public sealed class CreateWebhookSubscriptionInputValidator : AbstractValidator<CreateWebhookSubscriptionInput>
{
    public CreateWebhookSubscriptionInputValidator(EventCatalog catalog)
    {
        RuleFor(x => x.Url).MustBeValid(WebhookUrl.Create);
        RuleFor(x => x.Events).MustBeValid(events => EventFilter.Create(events, catalog.Names));
    }
}

public sealed class DeleteWebhookSubscriptionInputValidator : AbstractValidator<DeleteWebhookSubscriptionInput>
{
    public DeleteWebhookSubscriptionInputValidator()
        => RuleFor(x => x.SubscriptionId).NotEmpty().WithSuggestion("Use an id returned by list_webhook_subscriptions.");
}
