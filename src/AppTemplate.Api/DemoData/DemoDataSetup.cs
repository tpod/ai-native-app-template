using AppTemplate.Api.Actions.Http;

namespace AppTemplate.Api.DemoData;

/// <summary>
/// The demo data command: <c>POST /api/dev/demo-data</c>, and a button in the Aspire dashboard. Registered only in
/// Development; elsewhere none of it exists.
/// </summary>
internal static class DemoDataSetup
{
    public const string Path = "/api/dev/demo-data";

    public static WebApplicationBuilder AddDemoData(this WebApplicationBuilder builder)
    {
        if (builder.Environment.IsDevelopment())
        {
            foreach (var source in typeof(Program).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IDemoData))))
            {
                builder.Services.AddSingleton(typeof(IDemoData), source);
            }

            builder.Services.AddSingleton<DemoDataRunner>();
        }

        return builder;
    }

    /// <remarks>Needs no sign-in: whoever reaches a development instance can sign in as an administrator anyway.</remarks>
    public static void MapDemoData(this IEndpointRouteBuilder app)
    {
        if (app.ServiceProvider.GetService<DemoDataRunner>() is { } runner)
        {
            RequestDelegate run = async http => await (await runner.RunAsync(http.RequestAborted))
                .Match<IResult>(result => TypedResults.Ok(result), error => AppErrorProblemDetails.ToResult(error, http))
                .ExecuteAsync(http);
            app.MapPost(Path, run).AllowAnonymous().ExcludeFromDescription();
        }
    }
}
