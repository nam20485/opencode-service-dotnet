using Microsoft.Extensions.Logging;

namespace opencode_service_dotnet.Tests;

// Aspire-backed tests boot the full AppHost (Redis, opencode serve on fixed port 4096,
// apiservice, webfrontend). Running two stacks in parallel collides on the fixed port and
// starves small CI runners, so all AppHost tests share one collection to run sequentially.
[Collection("Aspire AppHost")]
public class WebTests
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(180);

    [Fact]
    public async Task GetWebResourceRootReturnsOkStatusCode()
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
            // Override the logging filters from the app's configuration
            logging.AddFilter(appHost.Environment.ApplicationName, LogLevel.Debug);
            logging.AddFilter("Aspire.", LogLevel.Debug);
            // To output logs to the xUnit.net ITestOutputHelper, consider adding a package from https://www.nuget.org/packages?q=xunit+logging
        });
        appHost.Services.ConfigureHttpClientDefaults(clientBuilder =>
        {
            clientBuilder.AddStandardResilienceHandler();
        });

        await using var app = await appHost.BuildAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        await app.StartAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);

        // Act
        var httpClient = app.CreateHttpClient("webfrontend");
        await app.ResourceNotifications.WaitForResourceHealthyAsync("webfrontend", cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        var response = await httpClient.GetAsync("/", cancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
