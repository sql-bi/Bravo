using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Win32;
using Windows.Win32.Foundation;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// Provides access to the executable that the test project build produces, which is a development
/// build. The test classes that start it belong to one xUnit collection, so they run one at a time.
/// </summary>
internal static class BravoExecutable
{
    public const string Collection = "Bravo.exe";

    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    // This is the host shutdown timeout. The process must exit within this time after its window closes.
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    private static readonly string[] s_proxyVariables = ["HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY"];

    /// <summary>
    /// Creates the start information for an application that stores its data in the specified directory.
    /// </summary>
    public static ProcessStartInfo CreateStartInfo(string appDataDirectory, params string[] arguments)
    {
        string[] allArguments = [$"--dev-data-folder={appDataDirectory}", .. arguments];
        var startInfo = new ProcessStartInfo(ReadPath(), allArguments) { UseShellExecute = false };

        // .NET reads the proxy from these variables before it reads the Windows proxy settings. Don't pass them
        // on from the test process, so that no test depends on the proxy of the machine it runs on.
        foreach (var name in s_proxyVariables)
        {
            startInfo.Environment.Remove(name);
        }

        // WebView2 reads its executable folder, its user data folder, and additional browser arguments from
        // WEBVIEW2_* variables. Don't pass them on either.
        foreach (var name in startInfo.Environment.Keys.Where(IsWebView2Variable).ToList())
        {
            startInfo.Environment.Remove(name);
        }

        return startInfo;
    }

    public static Task WaitForMainWindowAsync(Process process)
    {
        return WaitForStartAsync(process, () => HasMainWindow(process), "show its window");
    }

    /// <summary>
    /// Waits until the process has done what <paramref name="hasStarted"/> checks, and fails the test if the
    /// process ends first or doesn't do it within <see cref="StartTimeout"/>. The failure message names the
    /// <paramref name="action"/>, such as "show its window".
    /// </summary>
    public static async Task WaitForStartAsync(Process process, Func<bool> hasStarted, string action)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var start = Stopwatch.GetTimestamp();
        while (!hasStarted())
        {
            Assert.False(process.HasExited, $"Bravo ended before it could {action}.");
            Assert.True(Stopwatch.GetElapsedTime(start) < StartTimeout, $"Bravo didn't {action} in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    public static async Task<int> WaitForExitAsync(Process process, TimeSpan timeout)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            Assert.Fail($"The process {process.Id} did not end within {timeout}.");
        }

        return process.ExitCode;
    }

    /// <summary>
    /// Waits until the process has a visible top-level window that satisfies the predicate, and returns it.
    /// </summary>
    public static async Task<HWND> WaitForWindowAsync(Process process, Func<HWND, bool> predicate)
    {
        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            var windows = GetTopLevelWindows(process)
                .Where(window => TestPInvoke.IsWindowVisible(window) && predicate(window))
                .ToList();
            if (windows is [var window, ..])
            {
                return window;
            }

            Assert.False(process.HasExited, "Bravo ended before it showed the dialog.");
            Assert.True(Stopwatch.GetElapsedTime(start) < StartTimeout, "Bravo did not show the dialog in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }
    }

    private static unsafe List<HWND> GetTopLevelWindows(Process process)
    {
        var windows = new List<HWND>();
        _ = TestPInvoke.EnumWindows(
            (window, lParam) =>
            {
                uint processId;
                _ = TestPInvoke.GetWindowThreadProcessId(window, &processId);
                if (processId == process.Id)
                {
                    windows.Add(window);
                }

                return true;
            },
            default);

        return windows;
    }

    /// <summary>
    /// Sends a message to a window of the process and returns the answer.
    /// </summary>
    /// <remarks>
    /// SendMessage returns after the window has processed the message, which never happens if the window hangs.
    /// The wait therefore has a timeout, after which the test fails and kills the process.
    /// </remarks>
    public static async Task<nint> SendAsync(HWND window, uint message, WPARAM wParam, nint lParam)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answer = Task.Run(() => TestPInvoke.SendMessage(window, message, wParam, new LPARAM(lParam)).Value, cancellationToken);
        try
        {
            return await answer.WaitAsync(ShutdownTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            Assert.Fail($"The window did not answer the message 0x{message:X4} within {ShutdownTimeout}.");
            throw;
        }
    }

    public static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);

                // Wait for the exit. The test deletes its data directory next, and the application must have
                // released it.
                process.WaitForExit(ShutdownTimeout);
            }
        }
        catch (InvalidOperationException)
        {
            // The process was never started.
        }
    }

    /// <summary>
    /// Gets the path of the runtime configuration file that the build wrote next to the executable.
    /// </summary>
    public static string GetRuntimeConfigurationPath()
    {
        return Path.ChangeExtension(ReadPath(), ".runtimeconfig.json");
    }

    // The test project build records the executable path in this file.
    private static string ReadPath()
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "BravoExecutable.txt")).Trim();
    }

    private static bool IsWebView2Variable(string name)
    {
        return name.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasMainWindow(Process process)
    {
        process.Refresh();

        return process.MainWindowHandle != nint.Zero;
    }
}
