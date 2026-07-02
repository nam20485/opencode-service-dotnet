var builder = DistributedApplication.CreateBuilder(args);

var cache = builder.AddRedis("cache");

// Shared password used to authenticate against the opencode server (HTTP Basic,
// username "opencode"). Injected into both the server and its API consumers so they agree.
var opencodePassword = builder.Configuration["OPENCODE_SERVER_PASSWORD"] ?? "opencode-dev-password";

// OpenCode MCP server (declared first so the API and Web projects can reference its endpoint).
var opencode = builder.AddExecutable(
        name: "opencode-server",
        command: "opencode",
        workingDirectory: ".",
        args: ["serve", "--port", "4096", "--hostname", "localhost" ]
    )
    .WithHttpEndpoint(targetPort: 4096, name: "http", isProxied: false)
    .WithEnvironment("OPENCODE_SERVER_PASSWORD", opencodePassword);

var opencodeEndpoint = opencode.GetEndpoint("http");

var apiService = builder.AddProject<Projects.opencode_service_dotnet_ApiService>("apiservice")
     .WithHttpHealthCheck("/health")
    .WithEnvironment("OPENCODE_URL", opencodeEndpoint)
    .WithEnvironment("OPENCODE_SERVER_PASSWORD", opencodePassword);

builder.AddProject<Projects.opencode_service_dotnet_Web>("webfrontend")
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(cache)
    .WaitFor(cache)
    .WithReference(apiService)
    .WaitFor(apiService)
    .WithEnvironment("OPENCODE_URL", opencodeEndpoint)
    // The Web project hosts the Swagger UI + same-origin reverse proxy to the opencode
    // server, so it needs the Basic-auth password to inject server-side (never reaches the browser).
    .WithEnvironment("OPENCODE_SERVER_PASSWORD", opencodePassword);

builder.Build().Run();
