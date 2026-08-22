using System.Net.Http.Json;
using Microsoft.Extensions.Logging;

namespace opencode_service_dotnet.Tests;

// See WebTests: all AppHost-booting tests share one collection to avoid fixed-port collisions.
[Collection("Aspire AppHost")]
public class OpenCodeTests
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(180);

    [Fact]
    public async Task GetOpenCodeInfoReportsConnectedServer()
    {
        // The full AppHost stack (Docker Redis + DCP + opencode serve + two web apps) is not
        // given enough headroom on cold 2-core GitHub runners to become healthy; skip there.
        // Run locally or on a self-hosted runner (set SKIP_ASPIRE_TESTS=false to force).
        Assert.SkipWhen(
            Environment.GetEnvironmentVariable("CI") == "true"
                && Environment.GetEnvironmentVariable("SKIP_ASPIRE_TESTS") != "false",
            "Full-AppHost test skipped on hosted CI runners (cold 2-core startup never becomes healthy).");

        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.opencode_service_dotnet_AppHost>(cancellationToken);
        appHost.Services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Debug);
            logging.AddFilter(appHost.Environment.ApplicationName, LogLevel.Debug);
            logging.AddFilter("Aspire.", LogLevel.Debug);
        });
        appHost.Services.ConfigureHttpClientDefaults(clientBuilder =>
        {
            clientBuilder.AddStandardResilienceHandler();
        });

        await using var app = await appHost.BuildAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        await app.StartAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);

        // Wait for the API service (which hosts /opencode/info) to be healthy.
        await app.ResourceNotifications
            .WaitForResourceHealthyAsync("apiservice", cancellationToken)
            .WaitAsync(DefaultTimeout, cancellationToken);

        var httpClient = app.CreateHttpClient("apiservice");

        // Act — the opencode-server executable may still be starting up, so poll until it reports connected.
        var deadline = DateTimeOffset.UtcNow.Add(DefaultTimeout);
        OpenCodeInfo? info = null;
        while (DateTimeOffset.UtcNow < deadline)
        {
            info = await httpClient.GetFromJsonAsync<OpenCodeInfo>("/opencode/info", cancellationToken);
            if (info is { Connected: true })
            {
                break;
            }
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
        }

        // Assert
        Assert.NotNull(info);
        var status = info!;
        Assert.True(status.Connected, $"opencode server did not report connected within {DefaultTimeout.TotalSeconds}s (address: {status.Address}, error: {status.Error}).");
        Assert.False(string.IsNullOrWhiteSpace(status.Version), "opencode server version should be reported.");
        Assert.False(string.IsNullOrWhiteSpace(status.Address), "the address the client connects to should be reported.");
    }
}

/// <summary>Connection information for the opencode server (mirrors the API service DTO).</summary>
public sealed record OpenCodeInfo(
    bool Connected,
    bool Healthy,
    string? Version,
    string Address,
    string? Error = null);
