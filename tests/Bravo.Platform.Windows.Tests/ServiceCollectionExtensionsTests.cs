using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Installation;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Platform.Windows.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddWindowsPlatform_AddsDesktopInstanceDiscovery()
    {
        var services = new ServiceCollection();

        services.AddWindowsPlatform();

        var service = Assert.Single(services, service => service.ServiceType == typeof(IDesktopInstanceDiscovery));
        Assert.Equal(typeof(DesktopInstanceDiscovery), service.ImplementationType);
    }

    [Fact]
    public void AddWindowsPlatform_AddsInstallationSettings()
    {
        var services = new ServiceCollection();

        services.AddWindowsPlatform();

        var service = Assert.Single(services, service => service.ServiceType == typeof(IInstallationSettings));
        Assert.Equal(typeof(RegistryInstallationSettings), service.ImplementationType);
    }

    [Fact]
    public void AddWindowsPlatform_AddsPolicyReader()
    {
        var services = new ServiceCollection();

        services.AddWindowsPlatform();

        var service = Assert.Single(services, service => service.ServiceType == typeof(IPolicyReader));
        Assert.Equal(typeof(RegistryPolicyReader), service.ImplementationType);
    }
}
