using System.Collections.Concurrent;
using System.Collections.Generic;
using Bravo.Core;
using Bravo.Core.Files;

namespace Bravo.Tests.Shared;

/// <summary>
/// Records the files and the folders instead of opening them.
/// </summary>
internal sealed class FakeFileLauncher : IFileLauncher
{
    private readonly ConcurrentQueue<string> _files = new();
    private readonly ConcurrentQueue<string> _folders = new();

    public IReadOnlyList<string> Files => [.. _files];

    public IReadOnlyList<string> Folders => [.. _folders];

    /// <summary>
    /// What both methods return.
    /// </summary>
    public Result Result { get; set; } = Result.Success;

    public Result LaunchFile(string path)
    {
        _files.Enqueue(path);

        return Result;
    }

    public Result LaunchFolder(string path)
    {
        _folders.Enqueue(path);

        return Result;
    }
}
