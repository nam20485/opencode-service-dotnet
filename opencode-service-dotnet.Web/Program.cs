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

builder.Services.AddHttpClient<WeatherApiClient>(client =>
    {
        // This URL uses "https+http://" to indicate HTTPS is preferred over HTTP.
        // Learn more about service discovery scheme resolution at https://aka.ms/dotnet/sdschemes.
        client.BaseAddress = new("https+http://apiservice");
    });

// Dev-only Swagger UI + same-origin reverse proxy to the opencode server.
// The proxy injects the HTTP Basic auth password server-side so it never reaches the browser,
// and because the UI and proxy share an origin no CORS configuration is needed on opencode.
string? opencodeSpecJson = null;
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

    // Load the canonical opencode spec once and inject a relative `servers` entry pointing at the
    // proxy, so Swagger UI's "Try it out" targets the proxy regardless of the deployed host/port.
    var specPath = Path.Combine(AppContext.BaseDirectory, "opencode-openapi.json");
    if (File.Exists(specPath))
    {
        var spec = JsonNode.Parse(File.ReadAllText(specPath));
        if (spec is not null)
        {
            spec["servers"] = new JsonArray
            {
                new JsonObject { ["url"] = "/opencode-proxy", ["description"] = "opencode server (proxied)" }
            };
            opencodeSpecJson = spec.ToJsonString();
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
    // pointed at the spec endpoint below (which targets the proxied opencode server).
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "swagger";
        options.SwaggerEndpoint("/opencode-openapi.json", "opencode");
    });
}

app.UseHttpsRedirection();

app.UseAntiforgery();

app.UseOutputCache();

app.MapStaticAssets();

if (app.Environment.IsDevelopment())
{
    // Spec endpoint (with injected `servers`) consumed by the Swagger UI above.
    app.MapGet("/opencode-openapi.json", () => Results.Text(opencodeSpecJson ?? "{}", "application/json"));

    // Same-origin reverse proxy to the opencode server (auth injected server-side).
    app.MapReverseProxy();
}

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();
