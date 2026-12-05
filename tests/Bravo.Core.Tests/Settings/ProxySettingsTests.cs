using System;
using Bravo.Core.Settings;
using Xunit;

namespace Bravo.Core.Tests.Settings;

public sealed class ProxySettingsTests
{
    [Theory]
    [InlineData("proxy.contoso.com:8080")]
    [InlineData("http://proxy.contoso.com:8080")]
    [InlineData("https://10.0.0.1")]
    [InlineData("socks4://10.0.0.1:1080")]
    [InlineData("socks4a://proxy.contoso.com:1080")]
    [InlineData("SOCKS5://proxy.contoso.com:1080")]
    public void IsValidAddress_AddressWithOrWithoutAScheme_ReturnsTrue(string address)
    {
        Assert.True(ProxySettings.IsValidAddress(address));
    }

    [Theory]
    [InlineData("http://exa mple")]
    [InlineData("")]
    public void IsValidAddress_TextThatIsNotAnAddress_ReturnsFalse(string address)
    {
        Assert.False(ProxySettings.IsValidAddress(address));
    }

    // .NET fails every request that goes through a proxy with any other scheme.
    [Theory]
    [InlineData("ftp://proxy.contoso.com")]
    [InlineData("socks://proxy.contoso.com:1080")]
    [InlineData("file:///C:/proxy.pac")]
    public void IsValidAddress_SchemeThatDotNetDoesNotSupportForAProxy_ReturnsFalse(string address)
    {
        Assert.False(ProxySettings.IsValidAddress(address));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@".*\.contoso\.com; 10\..*;")]
    public void GetInvalidBypassPatterns_RegularExpressionsOrNoList_ReturnsNothing(string? bypassList)
    {
        Assert.Empty(ProxySettings.GetInvalidBypassPatterns(bypassList));
    }

    [Fact]
    public void GetInvalidBypassPatterns_EntryThatIsNotARegularExpression_ReturnsItTrimmed()
    {
        var invalid = ProxySettings.GetInvalidBypassPatterns("intranet; (unclosed ;other");

        Assert.Equal(["(unclosed"], invalid);
    }

    [Theory]
    [InlineData("proxy.contoso.com:8080", "http://proxy.contoso.com:8080/")]
    [InlineData("http://proxy.contoso.com:8080", "http://proxy.contoso.com:8080/")]
    [InlineData("socks5://10.0.0.1:1080", "socks5://10.0.0.1:1080/")]
    public void GetAddressUri_AddressWithOrWithoutAScheme_ReturnsTheAbsoluteUri(string address, string expected)
    {
        var settings = new ProxySettings { Address = address };

        Assert.Equal(new Uri(expected), settings.GetAddressUri());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("http://exa mple")]
    [InlineData("ftp://proxy.contoso.com")]
    public void GetAddressUri_NoAddressOrInvalidAddress_ReturnsNull(string? address)
    {
        var settings = new ProxySettings { Address = address };

        Assert.Null(settings.GetAddressUri());
    }

    [Fact]
    public void GetBypassPatterns_ListWithEmptyEntries_ReturnsTheTrimmedEntries()
    {
        var settings = new ProxySettings { BypassList = @".*\.contoso\.com; 10\..*;;" };

        Assert.Equal([@".*\.contoso\.com", @"10\..*"], settings.GetBypassPatterns());
    }

    [Fact]
    public void GetBypassPatterns_NoList_ReturnsNothing()
    {
        Assert.Empty(new ProxySettings().GetBypassPatterns());
    }
}
