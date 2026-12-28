using Aspire.Hosting.ApplicationModel;

var builder = DistributedApplication.CreateBuilder(args);

// Postgres in a Podman container (ASPIRE_CONTAINER_RUNTIME=podman in launchSettings); data persists in a volume.
var db = builder.AddPostgres("postgres").WithDataVolume().AddDatabase("appdb");

// Generated once, persisted to the AppHost user secrets. >= 48 chars, Api needs >= 32 UTF-8 bytes.
var signingKey = builder.AddParameter(
    "preview-signing-key",
    new GenerateParameterDefault { MinLength = 48, Special = false },
    secret: true,
    persist: true);

// Derives each webhook's signing secret; changing it changes every secret. Webhooks stay off until a host is allowed.
var webhookSigningKey = builder.AddParameter(
    "webhook-signing-key",
    new GenerateParameterDefault { MinLength = 48, Special = false },
    secret: true,
    persist: true);

// Derives the key each user's browser encrypts its stored pages with; changing it makes every browser start empty.
var clientCacheMasterKey = builder.AddParameter(
    "client-cache-master-key",
    new GenerateParameterDefault { MinLength = 48, Special = false },
    secret: true,
    persist: true);

// Derives the token of each agent that a user connects; changing it stops every connection.
var agentSigningKey = builder.AddParameter(
    "agent-signing-key",
    new GenerateParameterDefault { MinLength = 48, Special = false },
    secret: true,
    persist: true);

var api = builder.AddDotnetProject("api", "../AppTemplate.Api/AppTemplate.Api.csproj")
    .WithReference(db)
    .WaitFor(db)
    .WithEnvironment("Preview__SigningKey", signingKey)
    .WithEnvironment("Webhooks__SigningKey", webhookSigningKey)
    .WithEnvironment("ClientCache__MasterKey", clientCacheMasterKey)
    .WithEnvironment("Agents__SigningKey", agentSigningKey)
    .WithHttpCommand("/api/dev/demo-data", "Add demo data", commandOptions: new HttpCommandOptions
    {
        Description = "Fill the database with example records, through the app's own actions. A second time adds nothing.",
        IconName = "DatabaseArrowUp",
        IsHighlighted = true,
    });

builder.AddViteApp("web", "../web")
    .WithNpm(install: true, installCommand: "ci")
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();
