using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Bravo.Core;
using Bravo.Core.Links;

namespace Bravo.Tests.Shared;

/// <summary>
/// Records the addresses instead of opening the browser. Unlike the real one, it accepts any address.
/// </summary>
internal sealed class FakeBrowserLauncher : IBrowserLauncher
{
    private readonly ConcurrentQueue<Uri> _addresses = new();

    public IReadOnlyList<Uri> Addresses => [.. _addresses];

    /// <summary>
    /// What <see cref="Launch"/> returns.
    /// </summary>
    public Result Result { get; set; } = Result.Success;

    public Result Launch(Uri address)
    {
        _addresses.Enqueue(address);

        return Result;
    }
}
