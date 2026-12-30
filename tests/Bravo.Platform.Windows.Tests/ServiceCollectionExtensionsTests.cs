using System;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.Installation;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Platform.Windows.PowerBI.Service;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Platform.Windows.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    [Theory]
    [InlineData(typeof(IDesktopEngineClient), typeof(DesktopEngineClient))]
    [InlineData(typeof(IDesktopInstanceDiscovery), typeof(DesktopInstanceDiscovery))]
    [InlineData(typeof(IInstallationSettings), typeof(RegistryInstallationSettings))]
    [InlineData(typeof(IPolicyReader), typeof(RegistryPolicyReader))]
    [InlineData(typeof(IServiceAccountProtector), typeof(ServiceAccountProtector))]
    public void AddWindowsPlatform_AddsService(Type serviceType, Type implementationType)
    {
        var services = new ServiceCollection();

        services.AddWindowsPlatform();

        var service = Assert.Single(services, service => service.ServiceType == serviceType);
        Assert.Equal(implementationType, service.ImplementationType);
    }
}
