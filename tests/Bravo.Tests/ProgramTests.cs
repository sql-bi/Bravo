using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Bravo.Tests.WebView;
using Windows.Win32;
using Windows.Win32.Foundation;
using Xunit;

namespace Bravo.Tests;

/// <summary>
/// These tests start Bravo.exe, so they fail while another Bravo is open.
/// </summary>
public sealed class ProgramTests : IAsyncDisposable
{
    // Never change this ID. Every version of Bravo uses it to find the one that's already open.
    private static readonly SingleInstancePipe s_pipe = new("Bravo.8D4D9F1D39F94C7789D84729480D8198");

    private readonly string _dataFolder;
    private readonly List<Process> _processes = [];
    private readonly UserDataFolders _userDataFolders = new();

    public ProgramTests()
    {
        Assert.False(IsBravoRunning(), "Close Bravo before you run these tests.");

        _dataFolder = _userDataFolders.Create();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var process in _processes)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            process.Dispose();
        }

        // The pipe can outlive a killed process for a moment, and it would make the next test fail.
        await Wait.UntilAsync(() => !IsBravoRunning());
        await _userDataFolders.DeleteAsync();
    }

    [Theory]
    [InlineData]
    [InlineData("--server=localhost:1", "--database=name")]
    [InlineData("--server", "-x=1", "--urls=http://0.0.0.0:0", "@file")]
    public async Task Main_EndsWhenWindowCloses(params string[] args)
    {
        var bravo = await StartAndWaitForWindowAsync(args);

        await CloseAsync(bravo);
    }

    [Fact]
    public async Task Main_HoldsNameOfRunningBravo()
    {
        var bravo = await StartAndWaitForWindowAsync();
        var wasRunning = IsBravoRunning();
        var hasStartedHost = HasStartedHost(bravo);
        await CloseAsync(bravo);

        Assert.True(wasRunning);
        Assert.True(hasStartedHost);
        Assert.False(IsBravoRunning());
    }

    [Fact]
    public async Task Main_EndsWhenBravoIsAlreadyRunning()
    {
        var otherDataFolder = _userDataFolders.Create();
        var bravo = await StartAndWaitForWindowAsync();

        var other = Start(otherDataFolder, ["--server=localhost:1", "--database=name"]);
        await WaitForExitAsync(other);

        Assert.False(bravo.HasExited);
        Assert.Empty(Directory.GetFileSystemEntries(otherDataFolder));
        await CloseAsync(bravo);
    }

    [Fact]
    public async Task Main_StartsAgainWhileBravoCloses()
    {
        var bravo = await StartAndWaitForWindowAsync();

        Assert.True(bravo.CloseMainWindow());
        var next = await StartAndWaitForWindowAsync();
        var hasStartedHost = HasStartedHost(next);
        await WaitForExitAsync(bravo);
        await CloseAsync(next);

        // An error dialog has the same title as Bravo's window, but Bravo shows it without starting the host.
        Assert.True(hasStartedHost);
    }

    [Theory]
    [InlineData(PipeDirection.InOut, PipeTransmissionMode.Message, 10)] // A Bravo that doesn't answer
    [InlineData(PipeDirection.In, PipeTransmissionMode.Byte, 0)] // Bravo 1.0
    public async Task Main_ShowsErrorWhenRunningBravoIsNotReachable(
        PipeDirection direction,
        PipeTransmissionMode transmissionMode,
        int expectedSeconds)
    {
        await using var pipe = new NamedPipeServerStream(
            s_pipe.Name,
            direction,
            maxNumberOfServerInstances: 1,
            transmissionMode,
            PipeOptions.CurrentUserOnly);

        var stopwatch = Stopwatch.StartNew();
        var bravo = Start(_dataFolder);
        // The dialog has the same title as Bravo's window.
        await Wait.UntilAsync(() => HasOpenedWindow(bravo));
        stopwatch.Stop();
        var hasStartedHost = HasStartedHost(bravo);
        await CloseAsync(bravo);

        Assert.InRange(stopwatch.Elapsed.TotalSeconds, expectedSeconds, expectedSeconds + 5);
        Assert.False(hasStartedHost);
        Assert.Empty(Directory.GetFileSystemEntries(_dataFolder));
    }

    [Fact]
    public Task Main_EndsWhenRunningBravoShowsError() => UIThread.RunAsync(async () =>
    {
        // Bravo's browser can't start, because another one uses the same data folder with different options.
        using var otherWindow = new TestWindow(Path.Combine(_dataFolder, "WebView2"));
        otherWindow.WebView.CreationProperties.Language = "it";
        otherWindow.Show();
        await otherWindow.WebView.EnsureCoreWebView2Async();
        var bravo = Start(_dataFolder);
        await Wait.UntilAsync(() => HasOpenedWindow(bravo));
        await Wait.UntilAsync(() => HasOpenedDialog(bravo));

        var other = Start(_dataFolder);
        await WaitForExitAsync(other);

        Assert.True(HasOpenedDialog(bravo));
    });

    private static async Task CloseAsync(Process bravo)
    {
        Assert.True(bravo.CloseMainWindow());
        await WaitForExitAsync(bravo);
    }

    private static bool HasOpenedDialog(Process bravo)
    {
        var window = (HWND)bravo.MainWindowHandle;

        return PInvoke.GetLastActivePopup(window) != window;
    }

    private static bool HasOpenedWindow(Process bravo)
    {
        Assert.False(bravo.HasExited, "Bravo ended by itself.");
        bravo.Refresh();

        return bravo.MainWindowTitle == "Bravo for Power BI";
    }

    private static bool HasStartedHost(Process bravo)
    {
        return bravo.Modules.Cast<ProcessModule>().Any(module => module.ModuleName.Contains("Kestrel"));
    }

    private static bool IsBravoRunning()
    {
        return s_pipe.Exists;
    }

    private static async Task WaitForExitAsync(Process bravo)
    {
        await bravo.WaitForExitAsync(TestContext.Current.CancellationToken).WithTimeout();

        Assert.Equal(0, bravo.ExitCode);
    }

    private Process Start(string dataFolder, params string[] args)
    {
        // The build copies Bravo.exe and its files next to the tests.
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Bravo.exe"), args);
        startInfo.Environment["BRAVO_DATA_FOLDER"] = dataFolder;

        var process = Process.Start(startInfo)!;
        _processes.Add(process);

        return process;
    }

    private async Task<Process> StartAndWaitForWindowAsync(params string[] args)
    {
        var bravo = Start(_dataFolder, args);
        await Wait.UntilAsync(() => HasOpenedWindow(bravo));
        // The browser creates this folder when it starts.
        await Wait.UntilAsync(() => Directory.Exists(Path.Combine(_dataFolder, "WebView2", "EBWebView")));

        return bravo;
    }
}
