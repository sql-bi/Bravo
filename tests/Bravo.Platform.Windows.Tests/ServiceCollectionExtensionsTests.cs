using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Installation;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Platform.Windows.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddWindowsPlatform_AddsInstallationSettings()
    {
        var services = new ServiceCollection();

        services.AddWindowsPlatform();

        // Without them, Bravo would send telemetry even if the user refused it in the installer.
        var service = Assert.Single(services, service => service.ServiceType == typeof(IInstallationSettings));
        Assert.Equal(typeof(RegistryInstallationSettings), service.ImplementationType);
    }
}
