using System;
using Bravo.Core.PowerBIService;
using Xunit;

namespace Bravo.Core.Tests.PowerBIService;

public sealed class PowerBIAccessTokenTests
{
    // A token must never reach a log record or an exception message through string formatting.
    [Fact]
    public void ToString_AnyToken_DoesNotContainTheToken()
    {
        var accessToken = new PowerBIAccessToken("secret-access-token", DateTimeOffset.MaxValue);

        Assert.DoesNotContain("secret-access-token", accessToken.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-access-token", $"{accessToken}", StringComparison.Ordinal);
    }

    // The Analysis Services client library refuses a token without its expiry.
    [Fact]
    public void Constructor_TokenAndExpiry_KeepsBoth()
    {
        var expiresOn = new DateTimeOffset(2999, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var accessToken = new PowerBIAccessToken("secret-access-token", expiresOn);

        Assert.Equal("secret-access-token", accessToken.Token);
        Assert.Equal(expiresOn, accessToken.ExpiresOn);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Constructor_NullOrEmptyToken_ThrowsArgumentException(string? token)
    {
        Assert.ThrowsAny<ArgumentException>(() => new PowerBIAccessToken(token!, DateTimeOffset.MaxValue));
    }
}
