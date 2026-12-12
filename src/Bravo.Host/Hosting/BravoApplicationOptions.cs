using System.Collections.Generic;

namespace Bravo.Host.Hosting;

public sealed class BravoApplicationOptions
{
    public string? EnvironmentName { get; init; }

    public int Port { get; init; }

    /// <summary>
    /// Folders to serve the web UI from, in place of the copy in the build output, so that a new build of the web UI
    /// shows without a .NET build. When two folders have the same file, the first one wins.
    /// </summary>
    public IReadOnlyList<string> WebRootPaths { get; init; } = [];
}
