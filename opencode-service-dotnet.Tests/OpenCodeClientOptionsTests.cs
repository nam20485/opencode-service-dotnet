using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenCode.Client;

namespace opencode_service_dotnet.Tests;

public class OpenCodeClientOptionsTests
{
    [Fact]
    public void AddOpenCodeClient_BindsOptionsFromConfiguration()
    {
        // Arrange
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OPENCODE_URL"] = "http://opencode.example:1234",
                ["OPENCODE_SERVER_PASSWORD"] = "s3cret",
            })
            .Build();
        var services = new ServiceCollection();

        // Act
        services.AddOpenCodeClient(config);
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<OpenCodeClientOptions>>().Value;

        // Assert
        Assert.Equal("http://opencode.example:1234", options.BaseUrl);
        Assert.Equal("s3cret", options.Password);
    }

    [Fact]
    public void AddOpenCodeClient_RegisterClientSingleton()
    {
        // Arrange — the password is required: Kiota's BasicAuthenticationProvider rejects
        // null/empty credentials at construction time.
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OPENCODE_URL"] = "http://localhost:4096",
            ["OPENCODE_SERVER_PASSWORD"] = "unit-test-password",
        }).Build();
        var services = new ServiceCollection();

        // Act
        services.AddOpenCodeClient(config);
        using var provider = services.BuildServiceProvider();

        // Assert
        var client1 = provider.GetRequiredService<Client>();
        var client2 = provider.GetRequiredService<Client>();
        Assert.Same(client1, client2);
    }

    [Fact]
    public void AddOpenCodeClient_DelegateConfigureOverridesConfiguration()
    {
        // Arrange
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OPENCODE_URL"] = "http://from-config:4096",
        }).Build();
        var services = new ServiceCollection();

        // Act
        services.AddOpenCodeClient(config, options => options.BaseUrl = "http://from-delegate:1");
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<OpenCodeClientOptions>>().Value;

        // Assert
        Assert.Equal("http://from-delegate:1", options.BaseUrl);
    }

    [Fact]
    public void AddOpenCodeClient_RejectsNullArguments()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();

        Assert.Throws<ArgumentNullException>(() =>
            OpenCodeClientServiceCollectionExtensions.AddOpenCodeClient(null!, config));
        Assert.Throws<ArgumentNullException>(() => services.AddOpenCodeClient(null!));
    }

    [Fact]
    public async Task Client_SendsBasicAuthHeaderToOpencode()
    {
        // Arrange — fake the opencode server and inspect the Authorization header the
        // generated Kiota client sends via the DI wiring.
        using var listener = new System.Net.HttpListener();
        var prefix = "http://localhost:19876/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["OPENCODE_URL"] = "http://localhost:19876",
            ["OPENCODE_SERVER_PASSWORD"] = "pw-test",
        }).Build();
        var services = new ServiceCollection();
        services.AddOpenCodeClient(config);
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<Client>();

        var listenerTask = Task.Run(async () =>
        {
            var ctx = await listener.GetContextAsync();
            var auth = ctx.Request.Headers["Authorization"] ?? "";
            var body = """{"healthy":true,"version":"1.0.0-test"}""";
            ctx.Response.ContentType = "application/json";
            var buffer = System.Text.Encoding.UTF8.GetBytes(body);
            await ctx.Response.OutputStream.WriteAsync(buffer);
            ctx.Response.Close();
            return auth;
        });

        // Act
        var health = await client.Global.Health.GetAsync();

        // Assert
        var expected = "Basic " + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("opencode:pw-test"));
        Assert.Equal(expected, await listenerTask);
        Assert.True(health?.Healthy);
        Assert.Equal("1.0.0-test", health?.Version);
        listener.Stop();
    }
}
