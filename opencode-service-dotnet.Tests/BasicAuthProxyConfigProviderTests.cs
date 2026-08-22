using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using opencode_service_dotnet.Web;

namespace opencode_service_dotnet.Tests;

public class BasicAuthProxyConfigProviderTests
{
    private const string AppsettingsJson = """
        {
          "ReverseProxy": {
            "Routes": [
              {
                "RouteId": "opencode",
                "ClusterId": "opencode",
                "Match": { "Path": "/opencode-proxy/{**catch-all}" },
                "Transforms": [
                  { "PathRemovePrefix": "/opencode-proxy" },
                  { "RequestHeader": "Authorization", "Set": "Basic __OPENCODE_BASIC_TOKEN__" }
                ]
              },
              {
                "RouteId": "apiservice",
                "ClusterId": "apiservice",
                "Match": { "Path": "/api/{**catch-all}" },
                "Transforms": [ { "PathRemovePrefix": "/api" } ]
              }
            ],
            "Clusters": {
              "opencode": {
                "Destinations": { "opencode-server": { "Address": "http://localhost:4096/" } }
              },
              "apiservice": {
                "Destinations": { "apiservice-instance": { "Address": "http://apiservice/" } }
              }
            }
          }
        }
        """;

    private static IConfiguration BuildConfig(string? password) =>
        new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(AppsettingsJson)))
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OPENCODE_SERVER_PASSWORD"] = password,
            })
            .Build();

    private static BasicAuthProxyConfigProvider CreateProvider(string? password = "hunter2")
    {
        var config = BuildConfig(password);
        return new BasicAuthProxyConfigProvider(
            config,
            config.GetSection("ReverseProxy"),
            NullLogger<BasicAuthProxyConfigProvider>.Instance);
    }

    [Fact]
    public void GetConfig_ReplacesBasicAuthTokenPlaceholder()
    {
        var config = CreateProvider("hunter2").GetConfig();

        var route = Assert.Single(config.Routes, r => r.RouteId == "opencode");
        var authTransform = Assert.Single(route.Transforms!, t => t.ContainsKey("RequestHeader"));
        var expected = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("opencode:hunter2"));
        Assert.Equal(expected, authTransform["Set"]);
    }

    [Fact]
    public void GetConfig_LoadsRoutesAndClustersFromSection()
    {
        var config = CreateProvider().GetConfig();

        Assert.Equal(2, config.Routes.Count);
        Assert.Equal(2, config.Clusters.Count);
        Assert.Contains(config.Clusters, c => c.ClusterId == "opencode"
            && c.Destinations!["opencode-server"].Address == "http://localhost:4096/");
        Assert.Contains(config.Clusters, c => c.ClusterId == "apiservice"
            && c.Destinations!["apiservice-instance"].Address == "http://apiservice/");
        Assert.Contains(config.Routes, r => r.RouteId == "opencode"
            && r.Match.Path == "/opencode-proxy/{**catch-all}");
        Assert.Contains(config.Routes, r => r.RouteId == "apiservice"
            && r.Match.Path == "/api/{**catch-all}");
    }

    [Fact]
    public void GetConfig_KeepsNonPlaceholderTransformsIntact()
    {
        var config = CreateProvider().GetConfig();

        var apiRoute = config.Routes.Single(r => r.RouteId == "apiservice");
        var transform = Assert.Single(apiRoute.Transforms!);
        Assert.Equal("/api", transform["PathRemovePrefix"]);
    }

    [Fact]
    public void GetConfig_EmptyPasswordYieldsBasicAuthWithEmptySecret()
    {
        var config = CreateProvider(password: null).GetConfig();

        var expected = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("opencode:"));
        var authTransform = config.Routes.Single(r => r.RouteId == "opencode")
            .Transforms!.Single(t => t.ContainsKey("RequestHeader"));
        Assert.Equal(expected, authTransform["Set"]);
    }
}
