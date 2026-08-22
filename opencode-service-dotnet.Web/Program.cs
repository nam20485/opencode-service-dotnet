using System.Text;
using System.Text.Json.Nodes;
using opencode_service_dotnet.Web;
using opencode_service_dotnet.Web.Components;
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();
builder.AddRedisOutputCache("cache");

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Dev-only Swagger UI + same-origin reverse proxy to the opencode server.
// The proxy injects the HTTP Basic auth password server-side so it never reaches the browser,
// and because the UI and proxy share an origin no CORS configuration is needed on opencode.
string? opencodeSpecJson = null;
string? canonicalSpecJson = null;
if (builder.Environment.IsDevelopment())
{
    var opencodeUrl = builder.Configuration["OPENCODE_URL"]?.TrimEnd('/') ?? "http://localhost:4096";
    var opencodePassword = builder.Configuration["OPENCODE_SERVER_PASSWORD"];
    var basicToken = Convert.ToBase64String(Encoding.UTF8.GetBytes($"opencode:{opencodePassword}"));

    var routes = new[]
    {
        new RouteConfig
        {
            RouteId = "opencode",
            ClusterId = "opencode",
            Match = new RouteMatch { Path = "/opencode-proxy/{**catch-all}" },
            Transforms = new[]
            {
                // Strip the proxy prefix so the opencode server receives the real path,
                // and inject the Basic auth header server-side (password stays out of the browser).
                new Dictionary<string, string> { ["PathRemovePrefix"] = "/opencode-proxy" },
                new Dictionary<string, string> { ["RequestHeader"] = "Authorization", ["Set"] = $"Basic {basicToken}" },
            }
        }
    };
    var clusters = new[]
    {
        new ClusterConfig
        {
            ClusterId = "opencode",
            Destinations = new Dictionary<string, DestinationConfig>(StringComparer.OrdinalIgnoreCase)
            {
                ["opencode-server"] = new DestinationConfig { Address = opencodeUrl }
            }
        }
    };
    builder.Services.AddReverseProxy().LoadFromMemory(routes, clusters);

    // Load the curated and canonical opencode specs. Inject a relative `/opencode-proxy` server
    // entry at the front of the curated spec's servers array so Swagger UI's "Try it out" targets
    // the proxy regardless of the deployed host/port.
    var curatedSpecPath = Path.Combine(AppContext.BaseDirectory, "opencode-api.openapi.json");
    if (File.Exists(curatedSpecPath))
    {
        var curatedSpec = JsonNode.Parse(File.ReadAllText(curatedSpecPath));
        if (curatedSpec is not null)
        {
            var proxyServer = new JsonObject { ["url"] = "/opencode-proxy", ["description"] = "opencode server (proxied)" };
            var servers = new JsonArray();
            servers.Add(proxyServer);
            if (curatedSpec["servers"] is JsonArray existingServers)
            {
                foreach (var server in existingServers)
                {
                    if (server is JsonObject s && s["url"]?.GetValue<string>() != "/opencode-proxy")
                    {
                        servers.Add(server.DeepClone());
                    }
                }
            }
            curatedSpec["servers"] = servers;
            opencodeSpecJson = curatedSpec.ToJsonString();
        }
    }

    var canonicalSpecPath = Path.Combine(AppContext.BaseDirectory, "opencode-openapi.json");
    if (File.Exists(canonicalSpecPath))
    {
        var canonicalSpec = JsonNode.Parse(File.ReadAllText(canonicalSpecPath));
        if (canonicalSpec is not null)
        {
            canonicalSpec["servers"] = new JsonArray
            {
                new JsonObject { ["url"] = "/opencode-proxy", ["description"] = "opencode server (proxied)" }
            };
            canonicalSpecJson = canonicalSpec.ToJsonString();
        }
    }
}

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

if (app.Environment.IsDevelopment())
{
    // Swagger UI for the opencode server API. Serves the embedded swagger-ui assets at /swagger,
    // pointed at the spec endpoints below (which target the proxied opencode server).
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "swagger";
        options.SwaggerEndpoint("/opencode-openapi.json", "opencode");
        options.SwaggerEndpoint("/opencode-openapi-canonical.json", "opencode (canonical)");
    });
}

app.UseHttpsRedirection();

app.UseAntiforgery();

app.UseOutputCache();

app.MapStaticAssets();

if (app.Environment.IsDevelopment())
{
    // Curated spec endpoint consumed by the primary Swagger UI entry.
    app.MapGet("/opencode-openapi.json", () => Results.Text(opencodeSpecJson ?? "{}", "application/json"));

    // Canonical spec endpoint consumed by the "opencode (canonical)" Swagger UI entry.
    app.MapGet("/opencode-openapi-canonical.json", () => Results.Text(canonicalSpecJson ?? "{}", "application/json"));

    // Same-origin reverse proxy to the opencode server (auth injected server-side).
    app.MapReverseProxy();
}

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();
