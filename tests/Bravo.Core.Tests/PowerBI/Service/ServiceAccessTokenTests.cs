using System;
using Bravo.Core.PowerBI.Service;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceAccessTokenTests
{
    // A token can end up in a log record or an exception message only through ToString.
    [Fact]
    public void ToString_AnyToken_OmitsTokenValue()
    {
        var token = new ServiceAccessToken("test-access-token", DateTimeOffset.UnixEpoch);

        Assert.DoesNotContain("test-access-token", token.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Constructor_NullOrEmptyValue_ThrowsArgumentException(string? value)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ServiceAccessToken(value!, DateTimeOffset.UnixEpoch));
    }
}
