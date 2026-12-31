using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Platform.Windows.AnalysisServices;
using Xunit;

namespace Bravo.Platform.Windows.Tests.AnalysisServices;

public sealed class ProcessExtensionsTests
{
    [Fact]
    public async Task GetParentId_ReturnsProcessThatStartedIt()
    {
        using var child = StartChild();

        var parentId = child.GetParentId();
        await EndChildAsync(child);
        // Windows can still list a process for a moment after its exit.
        var isUnlisted = SpinWait.SpinUntil(() => child.GetParentId() is null, TimeSpan.FromSeconds(5));

        Assert.Equal(Environment.ProcessId, parentId);
        Assert.True(isUnlisted);
    }

    [Fact]
    public async Task GetListeningPort_ReturnsNullWithoutListener()
    {
        using var child = StartChild();

        var port = child.GetListeningPort();
        await EndChildAsync(child);

        Assert.Null(port);
    }

    /// <summary>
    /// Starts a process that runs until its standard input is closed.
    /// </summary>
    private static Process StartChild()
    {
        return Process.Start(new ProcessStartInfo("cmd.exe", "/d /c pause")
        {
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        })!;
    }

    private static async Task EndChildAsync(Process child)
    {
        child.StandardInput.Close();
        await child.WaitForExitAsync(TestContext.Current.CancellationToken);
    }
}
