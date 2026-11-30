using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Webhooks;

internal static class WebhookServiceCollectionExtensions
{
    internal static IServiceCollection AddWebhooks(this IServiceCollection services)
    {
        services.AddOptions<WebhookOptions>().BindConfiguration(WebhookOptions.Section).ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WebhookOptions>, WebhookOptionsValidator>());
        services.TryAddSingleton<WebhookSecrets>();
        services.TryAddSingleton<WebhookFanOut>();
        services.TryAddSingleton<WebhookSender>();

        // Redirects could lead off the allowlist. The app-wide handlers go too: resilience would retry inside one
        // attempt, and service discovery could rewrite an allowed host. URLs may hold tokens, so no request logging.
        services.AddHttpClient(WebhookSender.ClientName, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
            .ConfigureAdditionalHttpMessageHandlers((handlers, _) => handlers.Clear())
            .RemoveAllLoggers();
        return services;
    }
}
