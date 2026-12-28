using System.Collections.Concurrent;
using System.Collections.Generic;
using Bravo.Core;
using Bravo.Core.Files;

namespace Bravo.Tests.Shared;

/// <summary>
/// Records the folders instead of opening them.
/// </summary>
internal sealed class FakeFolderLauncher : IFolderLauncher
{
    private readonly ConcurrentQueue<string> _paths = new();

    public IReadOnlyList<string> Paths => [.. _paths];

    /// <summary>
    /// What <see cref="Launch"/> returns.
    /// </summary>
    public Result Result { get; set; } = Result.Success;

    public Result Launch(string path)
    {
        _paths.Enqueue(path);

        return Result;
    }
}
