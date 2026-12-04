using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

internal sealed partial class MsalCredential
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The account could not be removed from the sign-in token cache (error {ErrorCode}). It may sign in silently at the next sign-in.")]
    private partial void LogAccountNotRemoved(string errorCode);
}
