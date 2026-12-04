using System;
using System.Threading.Tasks;
using Bravo.Core.Errors;
using Bravo.Core.PowerBI.Service;
using Bravo.Platform.Windows.PowerBI.Service.Entra;
using Microsoft.Identity.Client;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBI.Service.Entra;

public sealed class MsalErrorMapperTests
{
    // Text that appears only in a Microsoft Entra ID response, such as the account name.
    private const string ResponseMarker = "response-marker-7f3a";

    private static readonly Uri s_authority = new("https://login.bravo.test/common");

    [Fact]
    public void ToSignInAttempt_SilentUiRequired_ReturnsInteractionRequired()
    {
        var exception = new MsalUiRequiredException("invalid_grant", ResponseMarker);

        var attempt = MsalErrorMapper.ToSignInAttempt(exception, SignInMethod.Broker, isInteractive: false);

        Assert.Equal(SignInOutcome.InteractionRequired, attempt?.Outcome);
        Assert.Null(attempt?.Claims);
    }

    [Fact]
    public void ToSignInAttempt_SilentClaimsChallenge_ReturnsInteractionRequiredWithClaims()
    {
        var exception = new MsalServiceException("interaction_required", ResponseMarker, 400, "test-claims", innerException: null);

        var attempt = MsalErrorMapper.ToSignInAttempt(exception, SignInMethod.SystemBrowser, isInteractive: false);

        Assert.Equal(SignInOutcome.InteractionRequired, attempt?.Outcome);
        Assert.Equal("test-claims", attempt?.Claims);
    }

    // A silent attempt that fails for any reason other than the network lets the next method try.
    [Theory]
    [InlineData(SignInMethod.Broker)]
    [InlineData(SignInMethod.SystemBrowser)]
    public void ToSignInAttempt_SilentNonNetworkError_ReturnsInteractionRequired(SignInMethod method)
    {
        var exception = new MsalServiceException("unknown_broker_error", ResponseMarker);

        var attempt = MsalErrorMapper.ToSignInAttempt(exception, method, isInteractive: false);

        Assert.Equal(SignInOutcome.InteractionRequired, attempt?.Outcome);
    }

    [Theory]
    [InlineData(SignInMethod.Broker)]
    [InlineData(SignInMethod.SystemBrowser)]
    public void ToSignInAttempt_UserClosesSignInWindow_ReturnsCanceled(SignInMethod method)
    {
        var exception = new MsalClientException(MsalError.AuthenticationCanceledError, "User canceled authentication.");

        var attempt = MsalErrorMapper.ToSignInAttempt(exception, method, isInteractive: true);

        Assert.Equal(SignInOutcome.Canceled, attempt?.Outcome);
    }

    // The broker on this machine doesn't work, but the sign-in can still succeed in the system browser.
    [Theory]
    [InlineData("unknown_broker_error")]
    [InlineData("wam_runtime_init_failed")]
    [InlineData("WAM_provider_error_3399811110")]
    public void ToSignInAttempt_BrokerFailsBeforeEntraResponds_ReturnsBrokerFailedWithoutExceptionMessage(string errorCode)
    {
        var exception = new MsalServiceException(errorCode, ResponseMarker);

        var attempt = MsalErrorMapper.ToSignInAttempt(exception, SignInMethod.Broker, isInteractive: true);

        Assert.Equal(SignInOutcome.BrokerFailed, attempt?.Outcome);
        Assert.Contains(errorCode, attempt?.FailureDetail, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseMarker, attempt?.FailureDetail, StringComparison.Ordinal);
    }

    // Microsoft Entra ID rejected the account, as a Conditional Access policy does. The browser would get the
    // same response, so the failure is an error and not a reason to try the browser.
    [Fact]
    public void ToSignInAttempt_BrokerSignInRejectedByEntra_ReturnsNull()
    {
        var exception = new MsalServiceException("access_denied", "AADSTS53003: Access has been blocked by Conditional Access policies.");

        Assert.Null(MsalErrorMapper.ToSignInAttempt(exception, SignInMethod.Broker, isInteractive: true));
    }

    [Fact]
    public void ToSignInAttempt_BrowserSignInFails_ReturnsNull()
    {
        var exception = new MsalServiceException("invalid_client", ResponseMarker);

        Assert.Null(MsalErrorMapper.ToSignInAttempt(exception, SignInMethod.SystemBrowser, isInteractive: true));
    }

    // A request that never reached Microsoft Entra ID is an error with its cause, in an interactive and in a
    // silent sign-in alike: no other method would get through either.
    [Theory]
    [InlineData(SignInMethod.Broker, false)]
    [InlineData(SignInMethod.Broker, true)]
    [InlineData(SignInMethod.SystemBrowser, false)]
    [InlineData(SignInMethod.SystemBrowser, true)]
    public void ToSignInAttempt_RequestDidNotReachEntra_ReturnsNull(SignInMethod method, bool isInteractive)
    {
        var cause = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires credentials.");
        var wrapped = new MsalServiceException("request_failed", ResponseMarker, cause);
        var timedOut = new MsalServiceException(MsalError.RequestTimeout, ResponseMarker, new TaskCanceledException());

        Assert.Null(MsalErrorMapper.ToSignInAttempt(wrapped, method, isInteractive));
        Assert.Null(MsalErrorMapper.ToSignInAttempt(timedOut, method, isInteractive));
    }

    [Fact]
    public void ToBravoException_NestedBravoException_ReturnsIt()
    {
        var cause = new BravoException(ErrorCode.ProxyAuthenticationRequired, "The proxy server requires credentials.");
        var exception = new MsalClientException("request_failed", ResponseMarker, new InvalidOperationException("Wrapped.", cause));

        Assert.Same(cause, MsalErrorMapper.ToBravoException(exception, s_authority));
    }

    [Fact]
    public void ToBravoException_HttpClientTimeout_ReturnsServerUnreachable()
    {
        var exception = new MsalServiceException(MsalError.RequestTimeout, ResponseMarker, new TaskCanceledException());

        var error = MsalErrorMapper.ToBravoException(exception, s_authority);

        Assert.Equal(ErrorCode.ServerUnreachable, error.Code);
        Assert.Contains("login.bravo.test", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ResponseMarker, error.ToString(), StringComparison.Ordinal);
    }

    // The MSAL exception contains the Microsoft Entra ID response, which includes the account name. The error
    // that the API logs and returns carries only the error codes.
    [Fact]
    public void ToBravoException_OtherFailure_ReturnsSignInFailedWithErrorCodeOnly()
    {
        var exception = new MsalServiceException("invalid_client", $"AADSTS7000218: {ResponseMarker}", 401);

        var error = MsalErrorMapper.ToBravoException(exception, s_authority);

        Assert.Equal(ErrorCode.SignInFailed, error.Code);
        Assert.Contains("invalid_client", error.Message, StringComparison.Ordinal);
        Assert.Null(error.InnerException);
        Assert.DoesNotContain(ResponseMarker, error.ToString(), StringComparison.Ordinal);
    }
}
