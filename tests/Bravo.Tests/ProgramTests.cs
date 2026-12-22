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
        var userDataFolders = new UserDataFolders();
        var userDataFolder = userDataFolders.Create();
        // The build copies Bravo.exe and its files next to the tests.
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Bravo.exe"));
        if (Environment.IsPrivilegedProcess)
        {
            // WebView2 ignores the variable below in an elevated process, such as a test run on a GitHub runner, and
            // the browser uses Bravo's own folder.
            userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Bravo",
                "WebView2");
        }
        else
        {
            startInfo.Environment["WEBVIEW2_USER_DATA_FOLDER"] = userDataFolder;
        }

        using var bravo = Process.Start(startInfo)!;
        try
        {
            await Wait.UntilAsync(() => HasOpenedWindow(bravo));
            // The browser creates this folder when it starts.
            await Wait.UntilAsync(() => Directory.Exists(Path.Combine(userDataFolder, "EBWebView")));

            Assert.True(bravo.CloseMainWindow());
            await bravo.WaitForExitAsync(TestContext.Current.CancellationToken).WithTimeout();

            Assert.Equal(0, bravo.ExitCode);
        }
        finally
        {
            if (!bravo.HasExited)
            {
                bravo.Kill(entireProcessTree: true);
            }

            await userDataFolders.DeleteAsync();
        }
    }

    private static bool HasOpenedWindow(Process bravo)
    {
        Assert.False(bravo.HasExited, "Bravo ended by itself.");
        bravo.Refresh();

        return bravo.MainWindowTitle == "Bravo for Power BI";
    }
}
