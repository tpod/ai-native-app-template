using System.Text.Json;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Mcp;
using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Api.Actions.Http;

public static class ActionEndpoints
{
    /// <summary>
    /// Whom the call was answered for. The web app compares it with its session: the tabs of a browser share one cookie,
    /// so after someone else signs in in another tab, this one would show and store their data as the first user's.
    /// </summary>
    public const string UserIdHeader = "X-User-Id";

    /// <summary>
    /// Maps one concrete route per registered descriptor:
    /// <c>POST /api/actions/{name}/preview</c> and <c>POST /api/actions/{name}</c> for mutations,
    /// <c>POST /api/queries/{name}</c> for queries. Errors are written as ProblemDetails.
    /// </summary>
    /// <remarks>Resolving the registry here builds it, so registration errors fail startup.</remarks>
    public static IEndpointRouteBuilder MapActions(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var registry = app.ServiceProvider.GetRequiredService<ActionRegistry>();

        foreach (var action in registry.All)
        {
            if (action.Kind == ActionKind.Mutation)
            {
                var previewName = ToolDescriptions.PreviewPrefix + action.Name;
                Describe(
                    app.MapPost($"/api/actions/{action.Name}/preview", (HttpContext http, ActionPipeline pipeline, CancellationToken ct)
                        => Handle(http, pipeline, action, "preview", (body, caller) => pipeline.PreviewAsync(action, body, caller, ct), ct)),
                    action, previewName, typeof(PreviewResponse));
                Describe(
                    app.MapPost($"/api/actions/{action.Name}", (HttpContext http, ActionPipeline pipeline, CancellationToken ct)
                        => Handle(http, pipeline, action, "execute", (body, caller) => pipeline.ExecuteAsync(action, body, caller, ct), ct)),
                    action, action.Name, typeof(ExecuteResponse));
            }
            else
            {
                Describe(
                    app.MapPost($"/api/queries/{action.Name}", (HttpContext http, ActionPipeline pipeline, CancellationToken ct)
                        => Handle(http, pipeline, action, "query", (body, caller) => pipeline.QueryAsync(action, body, caller, ct), ct)),
                    action, action.Name, action.OutputType!);
            }
        }

        return app;
    }

    /// <summary>OpenAPI metadata: operationId, description, request body, 200 type and one problem response per status the action can return.</summary>
    private static void Describe(RouteHandlerBuilder route, ActionDescriptor action, string operationId, Type success)
    {
        // Who may call it is the pipeline's question; the endpoint only refuses callers without a user.
        route.RequireAuthorization()
            .WithName(operationId)
            .WithDescription(ToolDescriptions.For(action, operationId))
            .Accepts(action.InputType, "application/json")
            .Produces(StatusCodes.Status200OK, success, "application/json");

        var errors = ActionErrorResponses.For(action, isExecute: action.Kind == ActionKind.Mutation && operationId == action.Name);
        route.WithMetadata(errors, action);
        foreach (var status in errors.CodesByStatus.Keys)
        {
            route.ProducesProblem(status);
        }
    }

    private static async Task<IResult> Handle<T>(
        HttpContext http,
        ActionPipeline pipeline,
        ActionDescriptor action,
        string phase,
        Func<JsonElement, ActionCaller, Task<OneOf<T, AppError>>> run,
        CancellationToken ct)
        where T : notnull
    {
        var identity = CallerIdentity.From(http.User);
        if (identity is not null)
        {
            http.Response.Headers[UserIdHeader] = identity.UserId.Value.ToString();
        }

        var caller = ActionCaller.Http(identity);
        var body = await ReadBodyAsync(http.Request, ct);
        if (body.TryPickT1(out var malformed, out var element))
        {
            return AppErrorProblemDetails.ToResult(await pipeline.RejectUnreadableAsync(action, phase, caller, malformed, ct), http);
        }

        var result = await run(element, caller);
        return result.Match(
            ok => TypedResults.Ok<object>(ok),
            error => AppErrorProblemDetails.ToResult(error, http));
    }

    /// <summary>Reads the raw body as one JSON value. Empty or unparsable → <c>request.malformed</c>; the shape is checked by the pipeline.</summary>
    private static async Task<OneOf<JsonElement, RequestMalformed>> ReadBodyAsync(HttpRequest request, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer, ct);
        if (buffer.Length == 0)
        {
            return new RequestMalformed("The request body is empty; send a JSON object.", "$");
        }

        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray());
            return document.RootElement.Clone();
        }
        catch (JsonException e)
        {
            return new RequestMalformed(
                $"The request body is not valid JSON (line {e.LineNumber + 1}, byte {e.BytePositionInLine + 1}).", e.Path ?? "$");
        }
    }
}
