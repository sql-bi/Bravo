using System.Collections.Generic;

namespace Bravo.Core.Startup;

internal static class StartupErrors
{
    /// <summary>
    /// Gets the error for the address of a Power BI workspace that isn't in the format that Bravo supports.
    /// </summary>
    public static Error InvalidWorkspaceAddress { get; } =
        new("startup/invalid-workspace-address", "The address of the workspace isn't valid.");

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
