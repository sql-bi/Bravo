using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Platform.Windows.SingleInstance;
using Xunit;

namespace Bravo.Tests.SingleInstance;

public sealed class ForegroundWindowTests
{
    [Fact]
    public Task Set_RestoresMinimizedWindow() => UIThread.RunAsync(() =>
    {
        using var window = new Form();
        window.Show();
        window.WindowState = FormWindowState.Maximized;
        window.WindowState = FormWindowState.Minimized;

        ForegroundWindow.Set(window.Handle);

        Assert.Equal(FormWindowState.Maximized, window.WindowState);

        return Task.CompletedTask;
    });
}
