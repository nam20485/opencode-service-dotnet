using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Microsoft.OpenApi.Reader;

namespace opencode_service_dotnet.Tests;

/// <summary>
/// Integration tests that boot the Web app in-process (no AppHost) and exercise the
/// docs/gateway surfaces: spec endpoints, Swagger UI, ReDoc, and the YARP route table.
/// </summary>
public class WebAppTests
{
    private static WebApplicationFactory<opencode_service_dotnet.Web.Program> CreateFactory() =>
        new WebApplicationFactory<opencode_service_dotnet.Web.Program>()
            .WithWebHostBuilder(webHost =>
            {
                webHost.UseEnvironment("Development");
                webHost.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["OPENCODE_SERVER_PASSWORD"] = "integration-test-password",
                    });
                });
            });

    [Fact]
    public async Task CuratedSpecEndpointReturnsValidOpenApi31Document()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/opencode-openapi.json");

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        var result = await OpenApiDocument.LoadAsync(stream, "json");

        Assert.Empty(result.Diagnostic?.Errors ?? []);
        Assert.NotNull(result.Document);
        Assert.True(result.Document!.Paths.Count > 100, "curated spec should carry the full opencode path set");
        // The Web app injects the relative /opencode-proxy server first for same-origin Try-it-out.
        Assert.StartsWith("/opencode-proxy", result.Document.Servers[0].Url);
    }

    [Fact]
    public async Task CanonicalSpecEndpointReturnsValidOpenApiDocument()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/opencode-openapi-canonical.json");

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        var result = await OpenApiDocument.LoadAsync(stream, "json");
        Assert.Empty(result.Diagnostic?.Errors ?? []);
    }

    [Theory]
    [InlineData("/swagger")]
    [InlineData("/swagger/index.html")]
    [InlineData("/redoc")]
    [InlineData("/redoc/index.html")]
    public async Task DocsUIsAreServed(string path)
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync(path);

        response.EnsureSuccessStatusCode();
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task HomePageReturnsOk()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/");

        response.EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task HealthEndpointsAreMappedInDevelopment()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        // /alive maps only the trivial "self" liveness check — always healthy.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/alive")).StatusCode);

        // /health aggregates readiness including the Redis output-cache integration; in this
        // in-process host there is no Redis (the AppHost normally provides it), so 503 is an
        // acceptable degraded state — what must NOT happen is 404 (endpoint unmapped).
        var health = await client.GetAsync("/health");
        Assert.True(health.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable,
            $"unexpected /health status: {health.StatusCode}");
    }

    [Fact]
    public async Task YarpProxyRouteRejectsUnknownDestination()
    {
        // The gateway routes /opencode-proxy/** to OPENCODE_URL. With no opencode server
        // listening locally, YARP must surface a 502/500 rather than 404 — proving the
        // route is mapped and the cluster attempted the destination.
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/opencode-proxy/global/health");

        Assert.NotEqual(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void YarpConfigProviderResolvesRoutesFromAppsettings()
    {
        using var factory = CreateFactory();
        using var scope = factory.Services.CreateScope();
        var provider = scope.ServiceProvider.GetServices<Yarp.ReverseProxy.Configuration.IProxyConfigProvider>()
            .OfType<opencode_service_dotnet.Web.BasicAuthProxyConfigProvider>()
            .Single();
        var config = provider.GetConfig();

        Assert.Contains(config.Routes, r => r.RouteId == "opencode");
        Assert.Contains(config.Routes, r => r.RouteId == "apiservice");
        // The placeholder must never survive into the live config.
        Assert.DoesNotContain(config.Routes.SelectMany(r => r.Transforms ?? [])
            .SelectMany(t => t.Values), v => v?.Contains("__OPENCODE_BASIC_TOKEN__") == true);
    }
}

/// <summary>
/// Integration tests for the ApiService (in-process): /opencode/info shape via the typed
/// client against a stubbed opencode server.
/// </summary>
public class ApiServiceTests
{
    private static WebApplicationFactory<opencode_service_dotnet.ApiService.Program> CreateFactory(int port) =>
        new WebApplicationFactory<opencode_service_dotnet.ApiService.Program>()
            .WithWebHostBuilder(webHost =>
            {
                webHost.UseEnvironment("Development");
                webHost.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["OPENCODE_URL"] = $"http://localhost:{port}",
                        ["OPENCODE_SERVER_PASSWORD"] = "api-test-pw",
                    });
                });
            });

    [Fact]
    public async Task OpenCodeInfoReportsHealthyStubServer()
    {
        using var stub = new StubOpencodeServer(19877);
        stub.Start();
        await using var factory = CreateFactory(stub.Port);
        var client = factory.CreateClient();

        var info = await client.GetFromJsonAsync<OpenCodeInfoDto>("/opencode/info");

        Assert.NotNull(info);
        Assert.True(info!.Connected);
        Assert.True(info.Healthy);
        Assert.Equal("9.9.9-stub", info.Version);
        Assert.StartsWith("http://localhost:19877", info.Address);
    }

    [Fact]
    public async Task OpenCodeInfoReportsErrorWhenServerDown()
    {
        await using var factory = CreateFactory(19999); // nothing listening
        var client = factory.CreateClient();

        var info = await client.GetFromJsonAsync<OpenCodeInfoDto>("/opencode/info");

        Assert.NotNull(info);
        Assert.False(info!.Connected);
        Assert.False(string.IsNullOrWhiteSpace(info.Error));
    }

    public sealed record OpenCodeInfoDto(
        bool Connected,
        bool Healthy,
        string? Version,
        string Address,
        string? Error = null);

    /// <summary>Minimal stand-in for the opencode server's /global/health endpoint.</summary>
    private sealed class StubOpencodeServer(int port) : IDisposable
    {
        private readonly HttpListener _listener = new();

        public int Port { get; } = port;

        public void Start()
        {
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    try
                    {
                        var ctx = await _listener.GetContextAsync();
                        var body = System.Text.Encoding.UTF8.GetBytes("""{"healthy":true,"version":"9.9.9-stub"}""");
                        ctx.Response.ContentType = "application/json";
                        await ctx.Response.OutputStream.WriteAsync(body);
                        ctx.Response.Close();
                    }
                    catch (ObjectDisposedException)
                    {
                        break;
                    }
                }
            });
        }

        public void Dispose() => _listener.Stop();
    }
}
