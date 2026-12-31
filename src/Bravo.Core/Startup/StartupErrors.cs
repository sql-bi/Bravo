using System.Collections.Generic;

namespace Bravo.Core.Startup;

internal static class StartupErrors
{
    /// <summary>
    /// Gets the error for an address that Bravo doesn't support yet, such as that of an Analysis Services server.
    /// </summary>
    public static Error UnsupportedServer { get; } =
        new("startup/unsupported-server", "Bravo doesn't support this type of server yet.");

    /// <summary>
    /// Returns the error for command-line arguments that aren't valid.
    /// </summary>
    /// <param name="messages">One sentence for each invalid argument.</param>
    public static Error InvalidArguments(IEnumerable<string> messages)
    {
        return new("startup/invalid-arguments", "Bravo was started with invalid arguments.")
        {
            Detail = string.Join(' ', messages),
        };
    }
}
