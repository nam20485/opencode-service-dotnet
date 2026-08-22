# OpenCodeService.Client

Typed .NET client for the [opencode](https://opencode.ai) server HTTP API, generated with
[Microsoft Kiota](https://github.com/microsoft/kiota) from the curated OpenAPI 3.1 description
shipped in this package (`openapi/opencode-api.openapi.json`).

## Install

Published to GitHub Packages (`https://nuget.pkg.github.com/nam20485/index.json`):

```bash
dotnet add package OpenCodeService.Client --source https://nuget.pkg.github.com/nam20485/index.json
```

## Usage with ASP.NET Core DI

```csharp
builder.Services.AddOpenCodeClient(builder.Configuration);
// Optional overrides:
builder.Services.AddOpenCodeClient(builder.Configuration, options =>
{
    options.BaseUrl = "http://localhost:4096";
    options.Password = Environment.GetEnvironmentVariable("OPENCODE_SERVER_PASSWORD");
});
```

Configuration keys (both optional):

- `OPENCODE_URL` — base URL of the opencode server (default `http://localhost:4096`).
- `OPENCODE_SERVER_PASSWORD` — password for HTTP Basic auth; the username is always `opencode`.

Then inject the generated Kiota client:

```csharp
public class MyService(Client opencode)
{
    public async Task<string?> GetServerVersionAsync(CancellationToken ct)
        => (await opencode.Global.Health.GetAsync(cancellationToken: ct))?.Version;
}
```

## Usage without DI

```csharp
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Abstractions.Authentication;
using OpenCode.Client;

var adapter = new HttpClientRequestAdapter(
    new BasicAuthenticationProvider("opencode", password))
{
    BaseUrl = "http://localhost:4096"
};
var client = new Client(adapter);
```

## Regenerating

The client is generated from `openapi/opencode-api.openapi.json` in the
[opencode-service-dotnet](https://github.com/nam20485/opencode-service-dotnet) repository:

```bash
./openapi/generate-client.sh
```
