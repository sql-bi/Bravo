using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Tests;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Xunit;
using Xunit.Sdk;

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

    // WebView2 looks for its runtime in the directory that this variable specifies, instead of the installed
    // one. Setting it for the process that the test starts changes nothing on the machine.
    private const string BrowserExecutableFolderVariable = "WEBVIEW2_BROWSER_EXECUTABLE_FOLDER";

    // The tests in which Bravo creates the WebView2 control set WaitForWebView2ToExit.
    private readonly TemporaryDirectory _appData = new();

    // What Bravo wrote to its standard error stream, where .NET reports an unhandled exception.
    private readonly StringBuilder _standardError = new();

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

            var answer = await SendAsync(window, TestPInvoke.WM_QUERYENDSESSION, default, CloseApplication);
            await SendAsync(window, TestPInvoke.WM_ENDSESSION, new WPARAM(1), CloseApplication);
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

            await SendAsync(dialog, TestPInvoke.WM_CLOSE, default, lParam: 0);
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(1223, exitCode);
            var logFile = Assert.Single(Directory.GetFiles(_appData.Combine("Logs")));
            var log = await File.ReadAllTextAsync(logFile, TestContext.Current.CancellationToken);
            Assert.Contains("because of the failure RuntimeNotFound", log, StringComparison.Ordinal);
            Assert.Contains("Bravo exited with exit code 1223.", log, StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The test can't be debugged on the machine where it fails, so the message says what happened there.
            throw new XunitException($"{exception.Message}{Describe(bravo)}", exception);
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

            var answer = await SendAsync(window, TestPInvoke.WM_QUERYENDSESSION, default, CloseApplication);
            await SendAsync(window, TestPInvoke.WM_ENDSESSION, new WPARAM(1), CloseApplication);
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(1, answer);
            Assert.Equal(ExitCode.WebViewRuntimeMissing, exitCode);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The test can't be debugged on the machine where it fails, so the message says what happened there.
            throw new XunitException($"{exception.Message}{Describe(bravo)}", exception);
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

    // SendMessage returns after the window has processed the message, which never happens if the window hangs.
    // The wait therefore has a timeout, after which the test fails and kills the process.
    private static async Task<nint> SendAsync(HWND window, uint message, WPARAM wParam, nint lParam)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answer = Task.Run(() => TestPInvoke.SendMessage(window, message, wParam, new LPARAM(lParam)).Value, cancellationToken);
        try
        {
            return await answer.WaitAsync(BravoExecutable.ShutdownTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            Assert.Fail($"The window did not answer the message 0x{message:X4} within {BravoExecutable.ShutdownTimeout}.");
            throw;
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

    // Waits until the main form has shown a dialog, and returns the dialog. The dialog is the visible window that
    // the main form owns. The search doesn't depend on which window is active, because Windows doesn't always
    // activate a window of a process that isn't in the foreground.
    private static async Task<HWND> WaitForOwnedDialogAsync(Process process)
    {
        var mainWindow = (HWND)process.MainWindowHandle;
        var start = Stopwatch.GetTimestamp();
        while (true)
        {
            var dialogs = GetTopLevelWindows(process)
                .Where(window => TestPInvoke.IsWindowVisible(window) && TestPInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER) == mainWindow)
                .ToList();
            if (dialogs is [var dialog, ..])
            {
                return dialog;
            }

            Assert.False(process.HasExited, "Bravo ended before it showed the dialog.");
            Assert.True(Stopwatch.GetElapsedTime(start) < BravoExecutable.StartTimeout, "Bravo did not show the dialog in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }
    }

    // Describes the state of the process for the message of a failed test: its windows, what it wrote to its
    // standard error stream, and its log file.
    private string Describe(Process process)
    {
        var mainWindow = process.HasExited ? default : (HWND)process.MainWindowHandle;
        var description = new StringBuilder();
        description.AppendLine();
        description.AppendLine(
            CultureInfo.InvariantCulture,
            $"Main window: {Format(mainWindow)}, last active popup: {Format(TestPInvoke.GetLastActivePopup(mainWindow))}, "
            + $"foreground window: {Format(TestPInvoke.GetForegroundWindow())}. "
            + $"Process exited: {process.HasExited}, responding: {!process.HasExited && process.Responding}. "
            + $"Interactive session: {Environment.UserInteractive}.");
        description.AppendLine("Top-level windows of the process:");
        foreach (var window in process.HasExited ? [] : GetTopLevelWindows(process))
        {
            description.AppendLine(
                CultureInfo.InvariantCulture,
                $"  {Format(window)}, class '{GetClassName(window)}', title '{GetTitle(window)}', "
                + $"owner {Format(TestPInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER))}, "
                + $"visible: {(bool)TestPInvoke.IsWindowVisible(window)}, enabled: {(bool)TestPInvoke.IsWindowEnabled(window)}");
        }

        description.AppendLine("Standard error:");
        lock (_standardError)
        {
            description.Append(_standardError);
        }

        description.AppendLine("Log file:");
        description.Append(ReadLog());

        return description.ToString();
    }

    private static string Format(HWND window)
    {
        return $"0x{(nint)window:X}";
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

    private static unsafe string GetClassName(HWND window)
    {
        const int Capacity = 256;
        var buffer = stackalloc char[Capacity];
        var length = TestPInvoke.GetClassName(window, buffer, Capacity);

        return new string(buffer, 0, length);
    }

    // For a window of another process, GetWindowText reads the title that Windows keeps and sends no message,
    // so it returns even if that process doesn't respond.
    private static unsafe string GetTitle(HWND window)
    {
        const int Capacity = 256;
        var buffer = stackalloc char[Capacity];
        var length = TestPInvoke.GetWindowText(window, buffer, Capacity);

        return new string(buffer, 0, length);
    }

    private Process StartBravoWithoutWebView2Runtime()
    {
        var emptyDirectory = Directory.CreateDirectory(_appData.Combine("NoWebView2Runtime"));
        var startInfo = BravoExecutable.CreateStartInfo(_appData.Path);
        startInfo.Environment[BrowserExecutableFolderVariable] = emptyDirectory.FullName;
        startInfo.RedirectStandardError = true;

        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Bravo did not start.");
        process.ErrorDataReceived += (_, e) =>
        {
            lock (_standardError)
            {
                _standardError.AppendLine(e.Data);
            }
        };
        process.BeginErrorReadLine();

        return process;
    }

    private Process StartBravo(params string[] arguments)
    {
        var startInfo = BravoExecutable.CreateStartInfo(_appData.Path, arguments);

        return Process.Start(startInfo) ?? throw new InvalidOperationException("Bravo did not start.");
    }
}
