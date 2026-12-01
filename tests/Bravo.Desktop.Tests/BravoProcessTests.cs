using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Windows.Win32;
using Windows.Win32.Foundation;
using Xunit;

namespace Bravo.Desktop.Tests;

/// <summary>
/// Tests the executable that the build of the test project produced, a development build, with real processes,
/// the single-instance names of a development build and a real window.
/// </summary>
[Collection(BravoExecutable.Collection)]
public sealed class BravoProcessTests : IDisposable
{
    // WM_QUERYENDSESSION and WM_ENDSESSION, with ENDSESSION_CLOSEAPP: the application is asked to end so
    // that its files can be replaced, and not because the session of the user ends.
    private const uint QueryEndSession = 0x0011;
    private const uint EndSession = 0x0016;
    private const int CloseApplication = 0x1;

    private readonly TemporaryFolder _dataFolder = new();

    public void Dispose()
    {
        _dataFolder.Dispose();
    }

    [Fact]
    public async Task Start_WhileAnInstanceRuns_HandsOverAndExitsAndTheInstanceGoesOnUntilItIsClosed()
    {
        using var first = StartBravo();
        using var second = new Process();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(first);

            second.StartInfo = CreateStartInfo("--server", "localhost:12345", "--database", "db");
            second.Start();
            var secondExitCode = await BravoExecutable.WaitForExitAsync(second, BravoExecutable.StartTimeout);
            var firstWasRunning = !first.HasExited;

            first.CloseMainWindow();
            var firstExitCode = await BravoExecutable.WaitForExitAsync(first, BravoExecutable.ShutdownTimeout);

            Assert.Equal(0, secondExitCode);
            Assert.True(firstWasRunning);
            Assert.Equal(0, firstExitCode);
        }
        finally
        {
            BravoExecutable.Kill(second);
            BravoExecutable.Kill(first);
        }
    }

    // Restart Manager sends these messages to the window of an application that holds files that an installation
    // replaces: first WM_QUERYENDSESSION, then WM_ENDSESSION. If the application returns TRUE and exits, its files
    // are replaced without a restart of Windows.
    [Fact]
    public async Task EndSession_AskedAsRestartManagerAsks_IsAllowedAndEndsTheProcessWithSuccess()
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
            Assert.Equal(0, exitCode);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // The message dialog is the only window of the process: the host is never built.
    [Fact]
    public async Task Start_WithPoliciesThatCannotBeRead_ShowsAMessageAndEndsWithItsCode()
    {
        using var registry = new TemporaryRegistryKey();
        var keyName = registry.DenyReading("Policies");
        using var bravo = StartBravo($"--dev-policy-key={keyName}");
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(bravo);
            var title = bravo.MainWindowTitle;

            bravo.CloseMainWindow();
            var exitCode = await BravoExecutable.WaitForExitAsync(bravo, BravoExecutable.ShutdownTimeout);

            Assert.Equal("Bravo for Power BI", title);
            Assert.Equal(ExitCode.PoliciesUnreadable, exitCode);
        }
        finally
        {
            BravoExecutable.Kill(bravo);
        }
    }

    // The single-instance ownership is released before the message dialog is shown. A second process therefore
    // reads the policies itself, and its activation is not handed over to a process that has no host to receive it.
    [Fact]
    public async Task Start_WhileTheMessageOfPoliciesThatCannotBeReadIsShown_ShowsItsOwnMessage()
    {
        using var registry = new TemporaryRegistryKey();
        var policyKey = $"--dev-policy-key={registry.DenyReading("Policies")}";
        using var first = StartBravo(policyKey);
        using var second = new Process();
        try
        {
            await BravoExecutable.WaitForMainWindowAsync(first);
            second.StartInfo = CreateStartInfo(policyKey);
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

    // SendMessage returns when the window has processed the message, and a window that hangs never does. The wait
    // therefore has a timeout: the test then fails and kills the process, which also ends the SendMessage call.
    private static async Task<nint> SendAsync(HWND window, uint message, WPARAM wParam)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answer = Task.Run(() => PInvoke.SendMessage(window, message, wParam, new LPARAM(CloseApplication)).Value, cancellationToken);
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
        return Process.Start(CreateStartInfo(arguments)) ?? throw new InvalidOperationException("Bravo did not start.");
    }

    private ProcessStartInfo CreateStartInfo(params string[] arguments)
    {
        return BravoExecutable.CreateStartInfo(_dataFolder.Path, arguments);
    }
}
