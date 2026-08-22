using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;
using Yarp.ReverseProxy.Configuration;

namespace opencode_service_dotnet.Web;

/// <summary>
/// YARP config provider that loads the gateway topology (clusters/routes/health checks)
/// from the <c>ReverseProxy</c> configuration section and injects the HTTP Basic
/// <c>Authorization</c> transform for the opencode cluster at runtime. The password comes
/// from <c>OPENCODE_SERVER_PASSWORD</c> and must never be written into appsettings.
/// </summary>
public sealed class BasicAuthProxyConfigProvider : IProxyConfigProvider
{
    private const string PlaceholderToken = "__OPENCODE_BASIC_TOKEN__";
    private readonly IConfiguration _configuration;
    private readonly IConfigurationSection _proxySection;
    private readonly ILogger<BasicAuthProxyConfigProvider> _logger;

    public BasicAuthProxyConfigProvider(
        IConfiguration configuration,
        IConfigurationSection proxySection,
        ILogger<BasicAuthProxyConfigProvider> logger)
    {
        _configuration = configuration;
        _proxySection = proxySection;
        _logger = logger;
    }

    public IProxyConfig GetConfig()
    {
        var password = _configuration["OPENCODE_SERVER_PASSWORD"];
        var basicToken = Convert.ToBase64String(Encoding.UTF8.GetBytes($"opencode:{password}"));

        var routes = _proxySection.GetSection("Routes").Get<List<SerializableRoute>>()
            ?? throw new InvalidOperationException("ReverseProxy:Routes section is missing.");
        var clusters = _proxySection.GetSection("Clusters").Get<Dictionary<string, SerializableCluster>>()
            ?? throw new InvalidOperationException("ReverseProxy:Clusters section is missing.");

        var routeConfigs = routes.Select(r => new RouteConfig
        {
            RouteId = r.RouteId ?? throw new InvalidOperationException("ReverseProxy route is missing RouteId."),
            ClusterId = r.ClusterId ?? throw new InvalidOperationException($"ReverseProxy route '{r.RouteId}' is missing ClusterId."),
            Order = r.Order,
            Match = new RouteMatch { Path = r.Match?.Path },
            Transforms = r.Transforms?
                .Select(t => t.ToDictionary(kv => kv.Key, kv =>
                    kv.Value?.Contains(PlaceholderToken, StringComparison.Ordinal) == true
                        ? kv.Value.Replace(PlaceholderToken, basicToken)
                        : (kv.Value ?? string.Empty)))
                .ToList(),
        }).ToList();

        var clusterConfigs = clusters.Select(kvp => new ClusterConfig
        {
            ClusterId = kvp.Key,
            LoadBalancingPolicy = kvp.Value.LoadBalancingPolicy,
            HealthCheck = kvp.Value.HealthCheck,
            Destinations = kvp.Value.Destinations?.ToDictionary(
                d => d.Key,
                d => new DestinationConfig { Address = d.Value.Address ?? "http://localhost/" },
                StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, DestinationConfig>(StringComparer.OrdinalIgnoreCase),
        }).ToList();

        return new RuntimeConfig(routeConfigs, clusterConfigs);
    }

    private sealed record RuntimeConfig(IReadOnlyList<RouteConfig> Routes, IReadOnlyList<ClusterConfig> Clusters) : IProxyConfig
    {
        public IChangeToken ChangeToken { get; } = new CancellationChangeToken(CancellationToken.None);
    }

    private sealed class SerializableRoute
    {
        public string? RouteId { get; set; }
        public string? ClusterId { get; set; }
        public int? Order { get; set; }
        public SerializableMatch? Match { get; set; }
        public List<Dictionary<string, string>>? Transforms { get; set; }
    }

    private sealed class SerializableMatch
    {
        public string? Path { get; set; }
    }

    private sealed class SerializableCluster
    {
        public string? LoadBalancingPolicy { get; set; }
        public HealthCheckConfig? HealthCheck { get; set; }
        public Dictionary<string, SerializableDestination>? Destinations { get; set; }
    }

    private sealed class SerializableDestination
    {
        public string? Address { get; set; }
    }
}
