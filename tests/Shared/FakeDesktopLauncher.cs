using System;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Tests.Shared;

/// <summary>
/// Records the file instead of opening it, and returns the given result.
/// </summary>
internal sealed class FakeDesktopLauncher(Result<DesktopLaunch> result) : IDesktopLauncher
{
    public Result<DesktopLaunch> Result { get; set; } = result;

    /// <summary>
    /// What happens when Power BI Desktop starts.
    /// </summary>
    public Action? OnLaunch { get; init; }

    public string? Path { get; private set; }

    public Result<DesktopLaunch> Launch(string path)
    {
        Path = path;
        OnLaunch?.Invoke();

        return Result;
    }
}
