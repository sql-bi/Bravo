using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Tests;

public sealed class ProgramTests
{
    [Theory]
    [InlineData]
    [InlineData("--server=localhost:1", "--database=name")]
    [InlineData("--server", "-x=1", "--urls=http://0.0.0.0:0", "@file")]
    public async Task Main_EndsWhenWindowCloses(params string[] args)
    {
        var userDataFolders = new UserDataFolders();
        var dataFolder = userDataFolders.Create();
        // The build copies Bravo.exe and its files next to the tests.
        var startInfo = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Bravo.exe"), args);
        startInfo.Environment["BRAVO_DATA_FOLDER"] = dataFolder;

        using var bravo = Process.Start(startInfo)!;
        try
        {
            await Wait.UntilAsync(() => HasOpenedWindow(bravo));
            // The browser creates this folder when it starts.
            await Wait.UntilAsync(() => Directory.Exists(Path.Combine(dataFolder, "WebView2", "EBWebView")));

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
