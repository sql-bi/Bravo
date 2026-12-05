using System;
using System.Net;
using System.Net.Http;
using Bravo.Core.Errors;
using Bravo.Core.Network;
using Xunit;

namespace Bravo.Core.Tests.Network;

public sealed class NetworkFailureTests
{
    private static readonly Uri s_destination = new("https://service.bravo.test/models?name=sales");

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, ErrorCode.ServerUnreachable)]
    [InlineData(HttpRequestError.ConnectionError, ErrorCode.ServerUnreachable)]
    [InlineData(HttpRequestError.SecureConnectionError, ErrorCode.SecureConnectionFailed)]
    [InlineData(HttpRequestError.ProxyTunnelError, ErrorCode.ProxyConnectionRefused)]
    public void TryCreate_KnownRequestError_CreatesTheErrorWithTheMatchingCode(HttpRequestError error, ErrorCode expected)
    {
        var exception = new HttpRequestException(error);

        var isCreated = NetworkFailure.TryCreate(exception, s_destination, out var failure);

        Assert.True(isCreated);
        Assert.NotNull(failure);
        Assert.Equal(expected, failure.Code);
        Assert.Same(exception, failure.InnerException);
    }

    [Fact]
    public void TryCreate_ProxyTunnelErrorWithStatus407_CreatesProxyAuthenticationRequired()
    {
        var exception = new HttpRequestException(
            HttpRequestError.ProxyTunnelError,
            statusCode: HttpStatusCode.ProxyAuthenticationRequired);

        _ = NetworkFailure.TryCreate(exception, s_destination, out var failure);

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, failure?.Code);
        Assert.Same(exception, failure?.InnerException);
    }

    // .NET puts the proxy address in the message of a tunnel failure, and the application logs the inner
    // exception. The address of a proxy that an environment variable specifies can have a user name and a
    // password.
    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ProxyAuthenticationRequired)]
    public void TryCreate_TunnelFailureWhoseMessageHasTheProxyUserInfo_RemovesItFromTheInnerException(HttpStatusCode status)
    {
        var exception = new HttpRequestException(
            HttpRequestError.ProxyTunnelError,
            $"The proxy tunnel request to proxy 'http://proxy-user:proxy-password@proxy.bravo.test:8080/' failed with status code '{(int)status}'.",
            statusCode: status);

        _ = NetworkFailure.TryCreate(exception, s_destination, out var failure);

        var inner = Assert.IsType<HttpRequestException>(failure?.InnerException);
        Assert.Equal(
            $"The proxy tunnel request to proxy 'http://proxy.bravo.test:8080/' failed with status code '{(int)status}'.",
            inner.Message);
        Assert.Equal((HttpRequestError.ProxyTunnelError, status), (inner.HttpRequestError, inner.StatusCode));
    }

    [Theory]
    [InlineData(HttpRequestError.Unknown)]
    [InlineData(HttpRequestError.HttpProtocolError)]
    [InlineData(HttpRequestError.ExtendedConnectNotSupported)]
    [InlineData(HttpRequestError.VersionNegotiationError)]
    [InlineData(HttpRequestError.UserAuthenticationError)]
    [InlineData(HttpRequestError.InvalidResponse)]
    [InlineData(HttpRequestError.ResponseEnded)]
    [InlineData(HttpRequestError.ConfigurationLimitExceeded)]
    public void TryCreate_OtherRequestError_ReturnsFalse(HttpRequestError error)
    {
        var exception = new HttpRequestException(error);

        var isCreated = NetworkFailure.TryCreate(exception, s_destination, out var failure);

        Assert.False(isCreated);
        Assert.Null(failure);
    }

    // A response with a non-success status code isn't a network failure. The caller decides what it means.
    [Fact]
    public void TryCreate_NonSuccessStatusCode_ReturnsFalse()
    {
        var exception = new HttpRequestException(HttpRequestError.Unknown, statusCode: HttpStatusCode.NotFound);

        var isCreated = NetworkFailure.TryCreate(exception, s_destination, out var failure);

        Assert.False(isCreated);
        Assert.Null(failure);
    }

    // The API sends the message to the web UI, so it names the destination host and no other part of the URI.
    [Fact]
    public void TryCreate_AnyError_MessageNamesOnlyTheDestinationHost()
    {
        var exception = new HttpRequestException(HttpRequestError.NameResolutionError);

        _ = NetworkFailure.TryCreate(exception, s_destination, out var failure);

        Assert.Equal("The server service.bravo.test can't be reached.", failure?.Message);
    }

    [Fact]
    public void CreateProxyAuthenticationRequired_NoInnerException_HasNone()
    {
        var failure = NetworkFailure.CreateProxyAuthenticationRequired(s_destination);

        Assert.Equal(ErrorCode.ProxyAuthenticationRequired, failure.Code);
        Assert.Null(failure.InnerException);
    }

    [Fact]
    public void CreateTimeout_AnyDestination_ReturnsServerUnreachableWithTheCancellationAsInnerException()
    {
        var cancellation = new OperationCanceledException();

        var failure = NetworkFailure.CreateTimeout(s_destination, cancellation);

        Assert.Equal(ErrorCode.ServerUnreachable, failure.Code);
        Assert.Same(cancellation, failure.InnerException);
    }
}
