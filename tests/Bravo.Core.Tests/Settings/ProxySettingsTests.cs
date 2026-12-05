using Bravo.Core.Settings;
using Xunit;

namespace Bravo.Core.Tests.Settings;

public sealed class ProxySettingsTests
{
    [Theory]
    [InlineData("proxy.contoso.com:8080")]
    [InlineData("http://proxy.contoso.com:8080")]
    [InlineData("https://10.0.0.1")]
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
}
