using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

// Reverse proxy gateway (YARP): routes /opencode-proxy/** to the opencode server (HTTP
// Basic auth injected server-side so the password never reaches the browser) and /api/**
// to the apiservice. Topology (clusters, health checks, routes) comes from appsettings;
// the Basic-auth transform is applied at runtime from OPENCODE_SERVER_PASSWORD via
// BasicAuthProxyConfigProvider.
builder.Services.AddReverseProxy();
builder.Services.AddSingleton<IProxyConfigProvider>(sp => new BasicAuthProxyConfigProvider(
    sp.GetRequiredService<IConfiguration>(),
    builder.Configuration.GetSection("ReverseProxy"),
    sp.GetRequiredService<ILogger<BasicAuthProxyConfigProvider>>()));

// API docs UIs: Swagger UI and ReDoc for the opencode server API, same-origin with the
// proxy so "Try it out" needs no CORS. (Middleware-only packages: UseSwaggerUI/UseReDoc.)

// Load the curated and canonical opencode specs. Inject a relative `/opencode-proxy` server
// entry at the front of the curated spec's servers array so the docs UIs' "Try it out" targets
// the proxy regardless of the deployed host/port.
string? opencodeSpecJson = null;
string? canonicalSpecJson = null;
LoadSpecs(builder.Environment.ContentRootPath);

void LoadSpecs(string contentRootPath)
{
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
    // The default HSTS value is 30 days. You should change this value for production scenarios.
    app.UseHsts();
}

// Swagger UI at /swagger for the opencode server API, pointed at the spec endpoints below
// (which target the proxied opencode server).
app.UseSwaggerUI(options =>
{
    options.RoutePrefix = "swagger";
    options.SwaggerEndpoint("/opencode-openapi.json", "opencode");
    options.SwaggerEndpoint("/opencode-openapi-canonical.json", "opencode (canonical)");
});

// ReDoc at /redoc rendering the same curated spec.
app.UseReDoc(options =>
{
    options.RoutePrefix = "redoc";
    options.SpecUrl("/opencode-openapi.json");
    options.DocumentTitle = "opencode API — ReDoc";
    // Feature-maxed layout to show off the spec's markup.
    options.ExpandResponses("all");
    options.RequiredPropsFirst();
    options.SortPropsAlphabetically();
    options.HideLoading();
    options.NoAutoAuth();
    options.PathInMiddlePanel();
    options.OnlyRequiredInSamples();
    options.NativeScrollbars();
});

app.UseHttpsRedirection();

app.UseAntiforgery();

app.UseOutputCache();

app.MapStaticAssets();

// Spec endpoints consumed by the docs UIs above.
app.MapGet("/opencode-openapi.json", () => Results.Text(opencodeSpecJson ?? "{}", "application/json"));
app.MapGet("/opencode-openapi-canonical.json", () => Results.Text(canonicalSpecJson ?? "{}", "application/json"));

// Reverse proxy gateway (all environments).
app.MapReverseProxy();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();

public partial class Program { }
