using System.Collections.Generic;

namespace Bravo.Core.Startup;

internal static class StartupErrors
{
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
