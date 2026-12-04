using Bravo.Core.PowerBI.Service;
using Microsoft.Extensions.Logging;
using TokenSource = Microsoft.Identity.Client.TokenSource;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

public sealed partial class MsalSignInClient
{
    // The method and the token source show how the account signed in without naming the account or its tenant.
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "An account signed in to Microsoft Entra ID with the {Method} method. The token came from {TokenSource}.")]
    private partial void LogSignedIn(SignInMethod method, TokenSource tokenSource);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The Windows broker failed to sign the account in. {FailureDetail}")]
    private partial void LogBrokerFailed(string? failureDetail);
}
