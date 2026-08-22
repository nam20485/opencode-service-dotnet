using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenCode.Client;

namespace opencode_service_dotnet.ApiService;

/// <summary>
/// Maps integration endpoints that surface information about the opencode server
/// reached through the registered Kiota <see cref="Client"/>.
/// </summary>
public static class OpenCodeInfoExtensions
{
    /// <summary>
    /// Adds <c>GET /opencode/info</c>, an informational endpoint that probes the
    /// opencode server (<c>/global/health</c>) via the typed client and reports its
    /// version and the address the client is connected to. Always returns 200 OK; use the
    /// <c>connected</c> field to determine availability.
    /// </summary>
    public static WebApplication MapOpenCodeInfoEndpoint(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapGet("/opencode/info", async (Client opencode, IOptions<OpenCodeClientOptions> options, CancellationToken cancellationToken) =>
        {
            const string fallbackAddress = "http://localhost:4096";
            var address = string.IsNullOrWhiteSpace(options.Value.BaseUrl)
                ? fallbackAddress
                : options.Value.BaseUrl;

            try
            {
                var health = await opencode.Global.Health
                    .GetAsync(cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                var healthy = health?.Healthy ?? false;
                return Results.Ok(new OpenCodeInfo(
                    Connected: healthy,
                    Healthy: healthy,
                    Version: health?.Version,
                    Address: address));
            }
            catch (Exception ex)
            {
                return Results.Ok(new OpenCodeInfo(
                    Connected: false,
                    Healthy: false,
                    Version: null,
                    Address: address,
                    Error: ex.Message));
            }
        })
        .WithName("GetOpenCodeInfo");

        return app;
    }
}

/// <summary>Information about the connection to the opencode server.</summary>
public sealed record OpenCodeInfo(
    bool Connected,
    bool Healthy,
    string? Version,
    string Address,
    string? Error = null);
