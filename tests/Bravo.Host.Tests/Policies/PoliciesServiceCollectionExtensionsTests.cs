using System;
using System.Security;
using Bravo.Core.Policies;
using Bravo.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Host.Tests.Policies;

public sealed class PoliciesServiceCollectionExtensionsTests
{
    [Fact]
    public void AddPolicies_AddsPoliciesOfReader()
    {
        var builder = new BravoHostBuilder(TestHostOptions.Create());
        builder.Services.AddSingleton<IPolicyReader>(FakePolicyReader.WithAllPolicies(false));
        using var host = builder.Build();

        var policies = host.Services.GetRequiredService<ApplicationPolicies>();

        Assert.False(policies.TelemetryEnabled);
    }

    [Fact]
    public void AddPolicies_ThrowsWithoutReader()
    {
        using var host = new BravoHostBuilder(TestHostOptions.Create()).Build();

        // A program that forgets the reader must not run as if the organization had set no policy.
        Assert.Throws<InvalidOperationException>(() => host.Services.GetRequiredService<ApplicationPolicies>());
    }

    [Fact]
    public void AddPolicies_ThrowsIfPoliciesCannotBeRead()
    {
        var error = PolicyException.ReadFailed("the registry", new SecurityException());
        var builder = new BravoHostBuilder(TestHostOptions.Create());
        builder.Services.AddSingleton<IPolicyReader>(new FakePolicyReader(error));
        using var host = builder.Build();

        var exception = Assert.Throws<InvalidOperationException>(
            () => host.Services.GetRequiredService<ApplicationPolicies>());

        Assert.Same(error, exception.InnerException);
    }
}
