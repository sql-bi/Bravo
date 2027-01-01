using System;
using Bravo.Core.AnalysisServices;
using Microsoft.AnalysisServices;
using Microsoft.Identity.Client;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices;

public sealed class AnalysisServicesErrorsTests
{
    public static TheoryData<Exception, string> Failures => new()
    {
        { new AsClientException("", new MsalClientException("authentication_canceled")), "sign-in-canceled" },
        { new AsClientException("", new MsalServiceException("access_denied", "Refused")), "access-denied" },
        {
            new AsClientException("", new MsalClientException("request_timeout") { IsRetryable = true }),
            "connection-failed"
        },
        { new MsalUiRequiredException("invalid_grant", "The token expired."), "access-denied" },
        { new ConnectionException("Not found"), "connection-failed" },
        { new AmoException("Refused"), "read-failed" },
        { new InvalidOperationException("Unexpected"), "read-failed" },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public void FromException_ReturnsReasonOfFailure(Exception exception, string code)
    {
        Assert.Equal($"analysis-services/{code}", AnalysisServicesErrors.FromException(exception).Code);
    }
}
