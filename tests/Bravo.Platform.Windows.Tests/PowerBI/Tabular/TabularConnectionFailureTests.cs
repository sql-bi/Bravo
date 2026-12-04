using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.PowerBI.Tabular;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Tabular;

// The client library reports a failure as an exception of its own, with the cause as an inner exception. The
// tests reproduce that shape with an InvalidOperationException in its place.
public sealed class TabularConnectionFailureTests
{
    private const string XmlaDataSource = "powerbi://cluster.bravo.test/v1.0/myorg/Finance";

    // The credential throws this exception when it can't refresh the access token without the user.
    [Fact]
    public void ToBravoException_NestedBravoException_ReturnsIt()
    {
        var signInRequired = new BravoException(ErrorCode.SignInRequired, "The account must sign in again.");
        var wrapper = new InvalidOperationException("Wrapped.", signInRequired);
        var failure = new InvalidOperationException("The token could not be refreshed.", wrapper);

        Assert.Same(signInRequired, TabularConnectionFailure.ToBravoException(failure, XmlaDataSource));
    }

    [Theory]
    [InlineData(HttpRequestError.NameResolutionError, null, ErrorCode.ServerUnreachable)]
    [InlineData(HttpRequestError.ConnectionError, null, ErrorCode.ServerUnreachable)]
    [InlineData(HttpRequestError.SecureConnectionError, null, ErrorCode.SecureConnectionFailed)]
    [InlineData(HttpRequestError.ProxyTunnelError, HttpStatusCode.ProxyAuthenticationRequired, ErrorCode.ProxyAuthenticationRequired)]
    [InlineData(HttpRequestError.ProxyTunnelError, HttpStatusCode.Forbidden, ErrorCode.ProxyConnectionRefused)]
    public void ToBravoException_LibraryRequestDidNotReachServer_ReturnsCauseCodeAndNamesDataSourceHost(
        HttpRequestError requestError,
        HttpStatusCode? status,
        ErrorCode expected)
    {
        var request = new HttpRequestException(requestError, "The request failed.", inner: null, statusCode: status);
        var failure = new InvalidOperationException("A connection cannot be made.", new WebException("Wrapped.", request));

        var error = TabularConnectionFailure.ToBravoException(failure, XmlaDataSource);

        Assert.Equal(expected, error.Code);
        Assert.Contains("cluster.bravo.test", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ToBravoException_RequestFailureWithoutNetworkErrorCode_ReturnsModelConnectionFailed()
    {
        var request = new HttpRequestException(HttpRequestError.InvalidResponse, "The response is not valid.");
        var failure = new InvalidOperationException("A connection cannot be made.", request);

        var error = TabularConnectionFailure.ToBravoException(failure, XmlaDataSource);

        Assert.Equal(ErrorCode.ModelConnectionFailed, error.Code);
        Assert.Same(failure, error.InnerException);
    }

    // The server name of a local engine is not a URL, so a failed connection to it has no network error code.
    [Fact]
    public void ToBravoException_LocalEngineFailure_ReturnsModelConnectionFailed()
    {
        var failure = new InvalidOperationException("A connection cannot be made.", new SocketException(10061));

        var error = TabularConnectionFailure.ToBravoException(failure, "localhost:51000");

        Assert.Equal(ErrorCode.ModelConnectionFailed, error.Code);
        Assert.Same(failure, error.InnerException);
    }
}
