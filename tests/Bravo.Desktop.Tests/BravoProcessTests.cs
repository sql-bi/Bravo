using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Bravo.Platform.Windows.Tests;
using Windows.Win32;
using Windows.Win32.Foundation;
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
    private const uint QueryEndSession = 0x0011;
    private const uint EndSession = 0x0016;
    private const int CloseApplication = 0x1;

    private readonly TemporaryDirectory _appData = new();

    public void Dispose()
    {
        _appData.Dispose();
    }

    [Fact]
    public async Task Start_MainWindowClosed_ExitsWithSuccessAndLeavesALogFile()
    {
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
    // Windows.
    [Fact]
    public async Task EndSession_SentAsRestartManagerSendsIt_IsAllowedAndExitsWithSuccess()
    {
        using var bravo = StartBravo();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            var window = (HWND)bravo.MainWindowHandle;

            var answer = await SendAsync(window, QueryEndSession, default);
            await SendAsync(window, EndSession, new WPARAM(1));
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal(1, answer);
            Assert.Equal(ExitCode.Success, exitCode);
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
    private static async Task<nint> SendAsync(HWND window, uint message, WPARAM wParam)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answer = Task.Run(() => TestPInvoke.SendMessage(window, message, wParam, new LPARAM(CloseApplication)).Value, cancellationToken);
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

    private Process StartBravo(params string[] arguments)
    {
        var startInfo = BravoExecutable.CreateStartInfo(_appData.Path, arguments);

        return Process.Start(startInfo) ?? throw new InvalidOperationException("Bravo did not start.");
    }
}
