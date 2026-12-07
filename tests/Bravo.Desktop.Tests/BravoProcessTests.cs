using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Tests;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// Tests the executable that the test project build produces, a development build, with a real process
/// and a real window.
/// </summary>
[Collection(BravoExecutable.Collection)]
public sealed class BravoProcessTests : IDisposable
{
    // WM_QUERYENDSESSION and WM_ENDSESSION with ENDSESSION_CLOSEAPP ask the application to exit so that its
    // files can be replaced, not because the user session is ending.
    private const int CloseApplication = 0x1;

    // The tests in which Bravo creates the WebView2 control set WaitForWebView2ToExit.
    private readonly TemporaryDirectory _appData = new();

    public void Dispose()
    {
        _appData.Dispose();
    }

    [Fact]
    public async Task Start_MainWindowClosed_ExitsWithSuccessAndLeavesALogFile()
    {
        _appData.WaitForWebView2ToExit = true;
        using var bravo = StartBravo();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);

            bravo.CloseMainWindow();
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(ExitCode.Success, exitCode);
            var logFile = Assert.Single(Directory.GetFiles(_appData.Combine("Logs")));
            var log = await File.ReadAllTextAsync(logFile, TestContext.Current.CancellationToken);
            Assert.EndsWith($"-{bravo.Id}.log", logFile, StringComparison.Ordinal);
            Assert.Contains($"Log file: {logFile}.", log, StringComparison.Ordinal);
            Assert.Contains("Bravo exited with exit code 0.", log, StringComparison.Ordinal);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // Restart Manager sends these messages to the window of an application that is using files an installation
    // needs to replace. If the application returns TRUE and exits, the files are replaced without restarting
    // Windows. The test sends them after WebView2 has been created, which is the state of an application that
    // the user has been working with. The form then closes WebView2 while it handles a message that another
    // process sent.
    [Fact]
    public async Task EndSession_SentAsRestartManagerSendsIt_IsAllowedAndExitsWithSuccess()
    {
        _appData.WaitForWebView2ToExit = true;
        using var bravo = StartBravo();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            await WaitForLogRecordAsync(bravo, "Created the WebView2 control.");
            var window = (HWND)bravo.MainWindowHandle;

            var answer = await BravoExecutable.SendAsync(window, TestPInvoke.WM_QUERYENDSESSION, default, CloseApplication);
            await BravoExecutable.SendAsync(window, TestPInvoke.WM_ENDSESSION, new WPARAM(1), CloseApplication);
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(1, answer);
            Assert.Equal(ExitCode.Success, exitCode);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    [Fact]
    public async Task Start_WebView2RuntimeNotFound_ShowsAMessageAndExitsWith1223()
    {
        using var bravo = StartBravoWithoutWebView2Runtime();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            var dialog = await WaitForOwnedDialogAsync(bravo);

            await BravoExecutable.SendAsync(dialog, TestPInvoke.WM_CLOSE, default, lParam: 0);
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(1223, exitCode);
            var logFile = Assert.Single(Directory.GetFiles(_appData.Combine("Logs")));
            var log = await File.ReadAllTextAsync(logFile, TestContext.Current.CancellationToken);
            Assert.Contains("because of the failure RuntimeNotFound", log, StringComparison.Ordinal);
            Assert.Contains("Bravo exited with exit code 1223.", log, StringComparison.Ordinal);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // The main form owns the message about a WebView2 failure, which is a modal dialog. An installation must
    // still be able to close the application while the message is shown.
    [Fact]
    public async Task EndSession_WhileTheWebView2FailureMessageIsShown_IsAllowedAndExits()
    {
        using var bravo = StartBravoWithoutWebView2Runtime();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            var window = (HWND)bravo.MainWindowHandle;
            _ = await WaitForOwnedDialogAsync(bravo);

            var answer = await BravoExecutable.SendAsync(window, TestPInvoke.WM_QUERYENDSESSION, default, CloseApplication);
            await BravoExecutable.SendAsync(window, TestPInvoke.WM_ENDSESSION, new WPARAM(1), CloseApplication);
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(1, answer);
            Assert.Equal(ExitCode.WebViewRuntimeMissing, exitCode);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // The host hasn't started when the message is shown, so the process has no other window.
    [Fact]
    public async Task Start_PolicyKeyCannotBeRead_ShowsAMessageAndExitsWithThePoliciesUnreadableCode()
    {
        using var registry = new TemporaryRegistryKey();
        var keyName = registry.DenyRead("Policies");
        using var bravo = StartBravo($"--dev-policy-key={keyName}");
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            var title = bravo.MainWindowTitle;

            bravo.CloseMainWindow();
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal("Bravo for Power BI", title);
            Assert.Equal(ExitCode.PoliciesUnreadable, exitCode);
            var logFile = Assert.Single(Directory.GetFiles(_appData.Combine("Logs")));
            var log = await File.ReadAllTextAsync(logFile, TestContext.Current.CancellationToken);
            Assert.Contains($@"Failed to read the policies from the registry key 'HKEY_CURRENT_USER\{keyName}'.", log, StringComparison.Ordinal);
            Assert.Contains("Bravo exited with exit code 5.", log, StringComparison.Ordinal);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // The second process uses the same data directory, so it finds the first instance, redirects its activation
    // and exits without writing a log file. Both processes have the same elevation level, as on a developer
    // machine and on the CI runner.
    [Fact]
    public async Task Start_WhileAnInstanceRuns_RedirectsAndExitsWithSuccessAndTheInstanceKeepsRunning()
    {
        _appData.WaitForWebView2ToExit = true;
        using var first = StartBravo();
        using var second = new Process();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(first);
            second.StartInfo = BravoExecutable.CreateStartInfo(_appData.Path, "--server", "localhost:12345", "--database", "db");
            second.Start();
            var secondExitCode = await BravoExecutable.WaitForExitAsync(second, BravoExecutable.StartTimeout);
            var firstWasRunning = !first.HasExited;

            first.CloseMainWindow();
            var firstExitCode = await BravoExecutable.WaitForExitAsync(first, BravoExecutable.ShutdownTimeout);

            Assert.Equal(ExitCode.Success, secondExitCode);
            Assert.True(firstWasRunning);
            Assert.Equal(ExitCode.Success, firstExitCode);
            var logFile = Assert.Single(Directory.GetFiles(_appData.Combine("Logs")));
            Assert.EndsWith($"-{first.Id}.log", logFile, StringComparison.Ordinal);
        }
        finally
        {
            BravoExecutable.Kill(second);
            BravoExecutable.Kill(first);
        }
    }

    // The first process unregisters its key before it shows the message. The second process therefore reads the
    // policies itself and shows the same message, instead of redirecting its activation to a process that has
    // no main form.
    [Fact]
    public async Task Start_WhilePoliciesUnreadableMessageIsShown_ShowsItsOwnMessage()
    {
        using var registry = new TemporaryRegistryKey();
        var policyKey = $"--dev-policy-key={registry.DenyRead("Policies")}";
        using var first = StartBravo(policyKey);
        using var second = new Process();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(first);
            second.StartInfo = BravoExecutable.CreateStartInfo(_appData.Path, policyKey);
            second.Start();
            await BravoExecutable.WaitForMainWindowAsync(second);

            second.CloseMainWindow();
            first.CloseMainWindow();
            var secondExitCode = await BravoExecutable.WaitForExitAsync(second, BravoExecutable.ShutdownTimeout);
            var firstExitCode = await BravoExecutable.WaitForExitAsync(first, BravoExecutable.ShutdownTimeout);

            Assert.Equal(ExitCode.PoliciesUnreadable, secondExitCode);
            Assert.Equal(ExitCode.PoliciesUnreadable, firstExitCode);
        }
        finally
        {
            BravoExecutable.Kill(second);
            BravoExecutable.Kill(first);
        }
    }

    // Waits until the log file of the running application contains the text.
    private async Task WaitForLogRecordAsync(Process process, string text)
    {
        var start = Stopwatch.GetTimestamp();
        while (!ReadLog().Contains(text, StringComparison.Ordinal))
        {
            Assert.False(process.HasExited, $"Bravo ended before it logged '{text}'.");
            Assert.True(Stopwatch.GetElapsedTime(start) < BravoExecutable.StartTimeout, $"Bravo did not log '{text}' in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }
    }

    // The application keeps the log file open for writing, so a reader must share it for reading and writing.
    private string ReadLog()
    {
        var logsDirectory = _appData.Combine("Logs");
        if (!Directory.Exists(logsDirectory) || Directory.GetFiles(logsDirectory) is not [var logFile])
        {
            return string.Empty;
        }

        using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    }

    // Waits until the main form has shown a dialog, and returns the dialog, which is the visible window that the
    // main form owns.
    private static Task<HWND> WaitForOwnedDialogAsync(Process process)
    {
        var mainWindow = (HWND)process.MainWindowHandle;

        return BravoExecutable.WaitForWindowAsync(
            process,
            window => TestPInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER) == mainWindow);
    }

    private Process StartBravoWithoutWebView2Runtime()
    {
        // With this option, WebView2 looks for its runtime in an empty directory, as on a computer where none is
        // installed. The WEBVIEW2_BROWSER_EXECUTABLE_FOLDER environment variable would do the same, but WebView2
        // ignores it in an elevated process, and the tests run elevated on a CI runner.
        var emptyDirectory = Directory.CreateDirectory(_appData.Combine("NoWebView2Runtime"));

        return StartBravo($"--dev-browser-executable-folder={emptyDirectory.FullName}");
    }

    private Process StartBravo(params string[] arguments)
    {
        var startInfo = BravoExecutable.CreateStartInfo(_appData.Path, arguments);

        return Process.Start(startInfo) ?? throw new InvalidOperationException("Bravo did not start.");
    }
}
