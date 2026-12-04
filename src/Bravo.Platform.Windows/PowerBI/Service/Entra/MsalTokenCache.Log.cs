using System;
using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBI.Service.Entra;

internal sealed partial class MsalTokenCache
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The sign-in token cache cannot be saved to its file. The user will have to sign in again the next time the application starts.")]
    private partial void LogCacheNotPersisted(Exception exception);
}
