using System;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.PowerBI.Service;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service;

public sealed class ServiceDiscoveryAddressTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Resolve_NoConfiguredAddress_ReturnsCommercialCloudAddress(string? configured)
    {
        Assert.Equal(new Uri("https://api.powerbi.com/"), ServiceDiscoveryAddress.Resolve(configured));
    }

    [Theory]
    [InlineData("https://api.powerbigov.us", "https://api.powerbigov.us/")]
    [InlineData(" https://api.high.powerbigov.us/ ", "https://api.high.powerbigov.us/")]
    [InlineData("https://gateway.bravo.test/power-bi", "https://gateway.bravo.test/power-bi/")]
    public void Resolve_ConfiguredHttpsAddress_ReturnsItWithTrailingSlash(string configured, string expected)
    {
        Assert.Equal(expected, ServiceDiscoveryAddress.Resolve(configured).AbsoluteUri);
    }

    // An organization configures an address so that its machines never contact the commercial cloud. An address
    // that can't be used must not send the request there.
    [Theory]
    [InlineData("http://api.powerbigov.us")]
    [InlineData("api.powerbigov.us")]
    [InlineData("file:///C:/discovery.json")]
    public void Resolve_ConfiguredAddressNotHttps_ThrowsInsteadOfFallingBack(string configured)
    {
        var exception = Assert.Throws<BravoException>(() => ServiceDiscoveryAddress.Resolve(configured));

        Assert.Equal(ErrorCode.ServiceRequestFailed, exception.Code);
    }
}
