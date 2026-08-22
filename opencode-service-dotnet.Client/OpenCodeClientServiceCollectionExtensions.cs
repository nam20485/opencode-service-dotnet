using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Serialization.Json;

namespace OpenCode.Client;

/// <summary>
/// Strongly-typed options for the OpenCode typed client.
/// </summary>
public sealed class OpenCodeClientOptions
{
    /// <summary>
    /// Base URL of the opencode server (e.g. <c>http://localhost:4096</c>).
    /// Defaults to the <c>OPENCODE_URL</c> configuration value injected by the Aspire AppHost.
    /// </summary>
    public string? BaseUrl { get; set; }

    /// <summary>
    /// Password used to authenticate against the opencode server (HTTP Basic, username
    /// <c>opencode</c>). Defaults to the <c>OPENCODE_SERVER_PASSWORD</c> configuration value.
    /// </summary>
    public string? Password { get; set; }
}

/// <summary>
/// ASP.NET Core DI extensions that register the strongly-typed Kiota <see cref="Client"/>
/// used to call the opencode server.
/// </summary>
public static class OpenCodeClientServiceCollectionExtensions
{
    private const string DefaultBaseUrl = "http://localhost:4096";

    /// <summary>
    /// Registers the OpenCode typed client. The server URL is resolved from the
    /// <c>OPENCODE_URL</c> configuration key (injected by the AppHost) unless overridden
    /// through <paramref name="configure"/>.
    /// </summary>
    public static IServiceCollection AddOpenCodeClient(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<OpenCodeClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<OpenCodeClientOptions>()
            .Configure(options =>
            {
                options.BaseUrl = configuration["OPENCODE_URL"];
                options.Password = configuration["OPENCODE_SERVER_PASSWORD"];
            })
            .Configure(configure ?? (_ => { }));

        // Register the Kiota JSON serialization factories into the default registries.
        ApiClientBuilder.RegisterDefaultSerializer<JsonSerializationWriterFactory>();
        ApiClientBuilder.RegisterDefaultDeserializer<JsonParseNodeFactory>();

        // The opencode server authenticates requests with HTTP Basic (username "opencode").
        const string opencodeUserName = "opencode";

        // The Kiota client and its request adapter are stateless and reuse a shared
        // HttpClient internally, so a singleton lifetime is safe and efficient.
        services.AddSingleton<Client>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<OpenCodeClientOptions>>().Value;
            var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl) ? DefaultBaseUrl : options.BaseUrl.TrimEnd('/');
            var password = options.Password ?? string.Empty;
            var adapter = new HttpClientRequestAdapter(new BasicAuthenticationProvider(opencodeUserName, password))
            {
                BaseUrl = baseUrl
            };
            return new Client(adapter);
        });

        return services;
    }
}
