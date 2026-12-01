using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Desktop.Development;
using Bravo.Desktop.Diagnostics;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// The executable that the build of the test project produced, a development build, for the tests that start it.
/// The application is single-instance, so the test classes that start it are in one xUnit collection and run one
/// after the other.
/// </summary>
internal static class BravoExecutable
{
    /// <summary>
    /// The collection of the test classes that start the executable.
    /// </summary>
    public const string Collection = "Bravo.exe";

    public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);

    // The time that the host has to shut down: after its window is closed, the process must exit within this time.
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(5);

    private static readonly string[] s_proxyVariables = ["HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY"];

    // The build of the test project records the path where the project of the executable built it. The executable
    // is started from there: that folder has all the files that it loads, and the output folder of the tests does
    // not. The application writes its data to the data folder of the test.
    public static ProcessStartInfo CreateStartInfo(string dataFolderPath, params string[] arguments)
    {
        string[] allArguments = [$"--dev-data-folder={dataFolderPath}", .. arguments];

        return CreateStartInfo(allArguments);
    }

    /// <summary>
    /// Creates the start information that runs the executable as the crash reporter, as the crashed process starts
    /// it: with the development options that the crashed process passes on. Without development options the crash
    /// reporter has no data folder and sends no telemetry.
    /// </summary>
    public static ProcessStartInfo CreateReporterStartInfo(string reportPath, DevelopmentOptions? development = null)
    {
        return CreateStartInfo(CrashReporter.CreateArguments(reportPath, development ?? DevelopmentOptions.None));
    }

    public static Task WaitForMainWindowAsync(Process process)
    {
        return WaitForStartAsync(process, () => HasMainWindow(process), "show its window");
    }

    /// <summary>
    /// Waits for a sign that the application has started, such as its window or a file that it writes.
    /// </summary>
    /// <param name="process">The application.</param>
    /// <param name="hasStarted">Returns whether the sign is present.</param>
    /// <param name="whatItDoes">
    /// What the application does when it starts, as the failure message words it, such as "show its window".
    /// </param>
    public static async Task WaitForStartAsync(Process process, Func<bool> hasStarted, string whatItDoes)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var start = Stopwatch.GetTimestamp();
        while (!hasStarted())
        {
            if (process.HasExited)
            {
                // A process that exits immediately with exit code 0 handed its activation over to a running instance.
                // Every development build uses the same instance names, so a development build of this user is
                // already running on this machine.
                Assert.SkipWhen(process.ExitCode == 0, "A development build of Bravo is running.");
                Assert.Fail($"Bravo ended with exit code {process.ExitCode} before it could {whatItDoes}.");
            }

            var waited = Stopwatch.GetElapsedTime(start);
            Assert.True(waited < StartTimeout, $"Bravo did not {whatItDoes} in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
        }
    }

    public static async Task<int> WaitForExitAsync(Process process, TimeSpan timeout)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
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

    private static ProcessStartInfo CreateStartInfo(IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo(ReadPath(), arguments) { UseShellExecute = false };

        // No test depends on the proxy of the machine. The proxy environment variables of the test process are not
        // passed to the application, which reads them before the Windows proxy settings.
        foreach (var name in s_proxyVariables)
        {
            start.Environment.Remove(name);
        }

        return start;
    }

    private static string ReadPath()
    {
        return File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "BravoExecutable.txt")).Trim();
    }

    private static bool HasMainWindow(Process process)
    {
        process.Refresh();

        return process.MainWindowHandle != nint.Zero;
    }

    public static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);

                // Wait for the exit: the test deletes its data folder next, and the application must have released
                // it by then.
                process.WaitForExit(ShutdownTimeout);
            }
        }
        catch (InvalidOperationException)
        {
            // The process was never started.
        }
    }
}
