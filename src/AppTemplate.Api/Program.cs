using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Http;
using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.DemoData;
using AppTemplate.Api.Features.WorkOrders; // example:line
using AppTemplate.Api.Mcp;
using AppTemplate.Api.Settings;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAppAuth();
builder.AddDemoData();

builder.Services.AddDbContext<AppDbContext, PostgresAppDbContext>(o => o.UseNpgsql(
    builder.Configuration.GetConnectionString("appdb") is { Length: > 0 } appdb
        ? appdb
        : throw new InvalidOperationException(
            "ConnectionStrings:appdb is not set. Run the app through the AppHost (dotnet run --project src/AppTemplate.AppHost), "
            + "which starts Postgres and supplies it, or set ConnectionStrings__appdb to a Postgres connection string.")));

builder.Services.AddAppProblemDetails();
builder.Services.AddActions();
builder.Services.AddSettings();
builder.Services.AddEventHandler<RepairFollowsWorkOrder>(); // example:line
builder.Services.AddEventHandler<WorkOrdersFollowRepair>(); // example:line
builder.Services.AddAppMcp();
builder.Services.AddAppOpenApi();

var app = builder.Build();

app.UseAppProblemDetails();
app.UseAppAuth();

app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}

app.MapDefaultEndpoints();
app.MapActions();
app.MapAppAuth();
app.MapDemoData();
app.MapLiveUpdates();
app.MapAppOpenApi();
app.MapAppMcp("/mcp");

// A RequestDelegate, not a lambda that returns IResult: the request delegate generator (see the project file) drops the
// pattern of a MapFallback that takes any other delegate, so both would catch every path.
RequestDelegate notFound = ctx => AppErrorProblemDetails.ToResult(new RequestNotFound(ctx.Request.Path.Value ?? "/"), ctx).ExecuteAsync(ctx);
app.MapFallback("/api/{**path}", notFound).AllowAnonymous();
app.MapFallback("/mcp/{**path}", notFound).AllowAnonymous();

// Registered last so it only catches paths the /api and /mcp fallbacks above do not claim.
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
