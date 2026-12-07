using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Tests.Logging;
using Bravo.Desktop.Tests.Telemetry;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.Debug;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// Tests what an unhandled exception does in the executable that the test project build produces. The
/// <c>--dev-crash</c> option makes that development build throw the exception.
/// </summary>
[Collection(BravoExecutable.Collection)]
public sealed class BravoProcessCrashTests : IDisposable
{
    // The exit code of a process that the .NET runtime ends because of an unhandled exception, which is the
    // exception code that the runtime uses for managed exceptions.
    private static readonly int s_unhandledExceptionExitCode = unchecked((int)0xE0434352);

    private readonly TemporaryDirectory _appData = new();

    public void Dispose()
    {
        _appData.Dispose();
    }

    private string LogDirectory => _appData.Combine("Logs");

    // A process that the runtime ends because of an unhandled exception reaches Windows Error Reporting, which
    // can send a report of it to Microsoft. These cases therefore run only on a CI runner.
    [Theory]
    [InlineData("start")]
    [InlineData("window")]
    [InlineData("thread")]
    [InlineData("service")]
    public async Task Crash_AnywhereInProcess_LogsAndSendsItAndShowsDialogUntilClosed(string place)
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "A crash reaches Windows Error Reporting, so it runs only on a CI runner.");

        // A crash while the host starts happens before the main form creates WebView2.
        _appData.WaitForWebView2ToExit = place != "start";
        await using var ingestion = new TestIngestion();
        WriteSettings("""{ "telemetryEnabled": true }""");

        // The process that the test starts inherits this error mode, so no Windows Error Reporting dialog
        // blocks the runner.
        _ = TestPInvoke.SetErrorMode(THREAD_ERROR_MODE.SEM_NOGPFAULTERRORBOX);
        using var bravo = StartBravo($"--dev-crash={place}", $"--dev-telemetry-endpoint={ingestion.Origin}");
        try
        {
            var item = await ingestion.WaitForItemAsync();

            // The dialog is a visible top-level window of the dialog box class, which the main form isn't.
            var dialog = await BravoExecutable.WaitForWindowAsync(bravo, IsDialogBox);
            await BravoExecutable.SendAsync(dialog, TestPInvoke.WM_CLOSE, default, lParam: 0);

            // The process ends through Windows Error Reporting, which can keep it running for longer than an
            // application takes to shut down.
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.StartTimeout);

            Assert.Equal(s_unhandledExceptionExitCode, exitCode);
            var data = item.GetProperty("data").GetProperty("baseData");
            Assert.Equal("Unhandled", data.GetProperty("properties").GetProperty("ExceptionKind").GetString());
            Assert.Contains(
                $"A crash that the command line asked for: {place}.",
                data.GetProperty("exceptions")[0].GetProperty("message").GetString(),
                StringComparison.OrdinalIgnoreCase);

            // The log record and the telemetry item have the same trace ID, which the dialog shows.
            var traceId = item.GetProperty("tags").GetProperty("ai.operation.id").GetString();
            var log = LogFile.ReadAllText(Assert.Single(Directory.GetFiles(LogDirectory, "*.log")));
            Assert.Contains(
                $"Critical {traceId} {typeof(UnhandledExceptionHandler).FullName}[1] Bravo is ending because of an unhandled exception.",
                log,
                StringComparison.Ordinal);

            // The crash is sent while its activity is current. The application turns off trace context
            // propagation, so the request doesn't tell the server the trace ID of the run.
            Assert.All(ingestion.RequestHeaders, headers => Assert.False(headers.ContainsKey("traceparent")));
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // Nothing crashes: the application logs the exception, sends it, and keeps running. The settings file
    // enables telemetry, so the outcome doesn't depend on the installation record of the machine.
    [Fact]
    public async Task Crash_TaskNobodyAwaits_LogsAndSendsItAndKeepsRunning()
    {
        _appData.WaitForWebView2ToExit = true;
        await using var ingestion = new TestIngestion();
        WriteSettings("""{ "telemetryEnabled": true }""");
        using var bravo = StartBravo("--dev-crash=unobserved", $"--dev-telemetry-endpoint={ingestion.Origin}");
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            var item = await ingestion.WaitForItemAsync();
            var data = item.GetProperty("data").GetProperty("baseData");
            Assert.Equal("A crash that the command line asked for: Unobserved.", data.GetProperty("exceptions")[0].GetProperty("message").GetString());
            Assert.False(data.GetProperty("properties").TryGetProperty("ExceptionKind", out _));

            bravo.CloseMainWindow();
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(ExitCode.Success, exitCode);
            var logFile = Assert.Single(Directory.GetFiles(LogDirectory, "*.log"));
            Assert.Contains("A task faulted, and its exception was never observed.", LogFile.ReadAllText(logFile), StringComparison.Ordinal);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // https://learn.microsoft.com/windows/win32/winmsg/about-window-classes#system-classes
    private static bool IsDialogBox(HWND window)
    {
        Span<char> className = stackalloc char[16];
        var length = TestPInvoke.GetClassName(window, className);

        return className[..length].SequenceEqual("#32770");
    }

    private void WriteSettings(string text)
    {
        File.WriteAllText(_appData.Combine("usersettings.json"), text);
    }

    private Process StartBravo(params string[] arguments)
    {
        return Process.Start(BravoExecutable.CreateStartInfo(_appData.Path, arguments))
            ?? throw new InvalidOperationException("Bravo did not start.");
    }
}
