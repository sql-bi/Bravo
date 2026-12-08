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
        var accessToken = new PowerBIAccessToken("secret-access-token");

        Assert.DoesNotContain("secret-access-token", accessToken.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret-access-token", $"{accessToken}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Constructor_NullOrEmptyToken_ThrowsArgumentException(string? token)
    {
        Assert.ThrowsAny<ArgumentException>(() => new PowerBIAccessToken(token!));
    }
}
