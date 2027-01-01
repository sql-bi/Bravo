using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Bravo.Core.PowerBI.Service;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.AdomdClient;
using Microsoft.Identity.Client;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceErrorsTests
{
    /// <summary>
    /// Gets what the library throws, and the error that it becomes. The codes come from sign-ins with the real window
    /// and from the library's own.
    /// </summary>
    public static TheoryData<Exception, string> Failures => new()
    {
        { new MsalClientException("authentication_canceled", "User canceled authentication."), "sign-in-canceled" },
        { new MsalServiceException("access_denied", "The user declined to consent."), "sign-in-canceled" },
        // After the user has signed in, it means that something else is missing, such as the administrator's consent.
        { new MsalUiRequiredException("invalid_grant", "AADSTS65001: No consent."), "sign-in-failed" },
        { CreateRetryableException(statusCode: 0), "not-connected" },
        { CreateRetryableException(statusCode: 503), "service-unavailable" },
        { new JsonException("Not JSON"), "service-unavailable" },
        { new HttpRequestException(HttpRequestError.NameResolutionError), "not-connected" },
        {
            new HttpRequestException(
                HttpRequestError.ProxyTunnelError,
                statusCode: HttpStatusCode.ProxyAuthenticationRequired),
            "proxy-authentication-required"
        },
        {
            new MsalServiceException("WAM_provider_error_3399614473", "IncorrectConfiguration"),
            "sign-in-window-failed"
        },
        { new MsalServiceException("unknown_broker_error", "Unexpected"), "sign-in-window-failed" },
        { new MsalClientException("wam_runtime_init_failed", "The library is missing."), "sign-in-window-failed" },
        { new MsalServiceException("invalid_client", "AADSTS7000218: The request is refused."), "sign-in-failed" },
        { new MsalClientException("state_mismatch", "The state doesn't match."), "sign-in-failed" },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void FromSignInException_ReturnsReasonOfFailure(Exception exception, string code)
    {
        var error = ServiceErrors.FromSignInException(exception);

        Assert.Equal($"power-bi/service/{code}", error.Code);
    }

    [Fact]
    public void FromSignInException_KeepsReasonThatMicrosoftGives()
    {
        const string Reason = "AADSTS65001: The administrator has not consented to use the application.";

        var error = ServiceErrors.FromSignInException(new MsalUiRequiredException("invalid_grant", Reason));

        Assert.Equal(Reason, error.Detail);
    }

    [Theory]
    [InlineData(typeof(ConnectionException), "connection-failed")]
    [InlineData(typeof(AdomdConnectionException), "connection-failed")]
    [InlineData(typeof(OperationCanceledException), "read-failed")]
    [InlineData(typeof(InvalidOperationException), "read-failed")]
    public void FromEngineException_DistinguishesConnectionErrors(Type exceptionType, string code)
    {
        // The constructors of the library's exceptions aren't public.
        var exception = (Exception)Activator.CreateInstance(exceptionType, nonPublic: true)!;

        var error = ServiceErrors.FromEngineException(exception);

        Assert.Equal($"power-bi/service/{code}", error.Code);
        Assert.Same(exception, error.Exception);
    }

    private static MsalServiceException CreateRetryableException(int statusCode)
    {
        return new MsalServiceException("3399942148", "Possible cause: no Internet connection", statusCode)
        {
            IsRetryable = true,
        };
    }
}
