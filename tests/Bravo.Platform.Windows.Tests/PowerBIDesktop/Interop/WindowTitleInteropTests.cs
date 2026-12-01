using System;
using System.Threading.Tasks;
using Bravo.Platform.Windows.PowerBIDesktop.Interop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop.Interop;

public sealed class WindowTitleInteropTests
{
    [Fact]
    public async Task GetMainWindowTitle_ProcessWithAVisibleWindow_ReturnsItsTitle()
    {
        var title = $"Sales {Guid.NewGuid():N} – Power BI Desktop";
        using var window = await TitledWindow.ShowAsync(title, TestContext.Current.CancellationToken);

        var read = WindowTitleInterop.GetMainWindowTitle(Environment.ProcessId);

        Assert.Equal(title, read);
    }

    // The process ID 0 is the idle process of Windows, which owns no window.
    [Fact]
    public void GetMainWindowTitle_ProcessWithoutAWindow_ReturnsNull()
    {
        var read = WindowTitleInterop.GetMainWindowTitle(processId: 0);

        Assert.Null(read);
    }
}
