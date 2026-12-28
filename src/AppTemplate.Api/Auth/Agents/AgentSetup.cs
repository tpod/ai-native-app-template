using AppTemplate.Api.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Auth.Agents;

/// <summary>Lets agents that users connected sign in with their token.</summary>
internal static class AgentSetup
{
    /// <summary>
    /// Call before a sign-in provider is added: the first scheme that claims a request gets it, and a request with a token
    /// must never reach the development sign-in, which would make it an administrator.
    /// </summary>
    public static void AddAgentConnections(this IServiceCollection services)
    {
        services.AddOptions<AgentOptions>().BindConfiguration(AgentOptions.Section).ValidateOnStart();
        services.AddSingleton<IValidateOptions<AgentOptions>, AgentOptionsValidator>();
        services.AddSingleton<AgentTokens>();
        services.AddScoped<GrantablePermissions>();
        services.AddScoped<AgentUsageStore>();
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, AgentTokenHandler>(AgentTokenHandler.SchemeName, null);
        services.Configure<RequestSchemeOptions>(o => o.Selectors.Add(http => AgentTokenHandler.Claims(http.Request) ? AgentTokenHandler.SchemeName : null));
    }
}
