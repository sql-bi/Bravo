using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Tests;

public sealed class ProgramTests
{
    [Fact]
    public async Task Main_EndsWhenWindowCloses()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userDataFolders = new UserDataFolders();
        var userDataFolder = userDataFolders.Create();
        // The build copies Bravo.exe and its files next to the tests.
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Bravo.exe"));
        // This variable points the browser's data at a test folder and leaves Bravo's own folder alone. WebView2
        // ignores it in an elevated process, such as a test run on a GitHub runner, which uses Bravo's folder instead.
        startInfo.Environment["WEBVIEW2_USER_DATA_FOLDER"] = userDataFolder;
        using var bravo = Process.Start(startInfo)!;
        try
        {
            await WaitUntilAsync(() => bravo.MainWindowTitle == "Bravo for Power BI", bravo);
            if (!Environment.IsPrivilegedProcess)
            {
                // The browser creates this folder when it starts.
                await WaitUntilAsync(() => Directory.Exists(Path.Combine(userDataFolder, "EBWebView")), bravo);
            }

            Assert.True(bravo.CloseMainWindow());
            await bravo.WaitForExitAsync(cancellationToken).WithTimeout();

            Assert.Equal(0, bravo.ExitCode);
        }
        finally
        {
            if (!bravo.HasExited)
            {
                bravo.Kill(entireProcessTree: true);
            }
        }

        // The folder can't be deleted until every browser process that Bravo started has exited.
        await userDataFolders.DeleteAsync();
        Assert.False(Directory.Exists(userDataFolder));
    }

    private static async Task WaitUntilAsync(Func<bool> condition, Process process)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.False(process.HasExited, "Bravo ended by itself.");
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "The condition wasn't met in 30 seconds.");
            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
            process.Refresh();
        }
    }
}
