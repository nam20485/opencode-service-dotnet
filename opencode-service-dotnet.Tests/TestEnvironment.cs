using System.Runtime.CompilerServices;

namespace opencode_service_dotnet.Tests;

/// <summary>
/// Test-host environment setup. Runs once before any test in the assembly.
/// </summary>
internal static class TestEnvironment
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        // The .NET 10 SDK's developer certificate is a leaf signed by the new "ASP.NET Core
        // dev CA" (not self-signed). DCP 0.24.3 (Aspire.Hosting.Orchestration 13.4.6) rejects
        // it: "no self-signed root certificate found in PEM data" — and the AppHost then never
        // starts, timing out in KubernetesService.EnsureKubernetesAsync. Opting out makes DCP
        // use its own ephemeral certificate, which it can always load.
        // https://aspire.dev/app-host/certificate-configuration/#developer-certificate-for-dcp-communication
        Environment.SetEnvironmentVariable("ASPIRE_DCP_USE_DEVELOPER_CERTIFICATE", "false");
    }
}
