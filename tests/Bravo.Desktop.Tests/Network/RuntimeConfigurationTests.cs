using System.IO;
using System.Text.Json;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Verifies the runtime configuration file that the build writes next to <c>Bravo.exe</c>.
/// </summary>
public sealed class RuntimeConfigurationTests
{
    // With the switch off, no HttpClient in the process adds a traceparent header to a request. That includes
    // a client that a library created before the application set the process defaults. The switch isn't set in
    // the test process, where the other network tests cover the application's own code.
    [Fact]
    public void RuntimeConfiguration_HttpActivityPropagation_IsDisabled()
    {
        using var configuration = JsonDocument.Parse(File.ReadAllText(BravoExecutable.GetRuntimeConfigurationPath()));

        var properties = configuration.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");

        Assert.False(properties.GetProperty("System.Net.Http.EnableActivityPropagation").GetBoolean());
    }
}
