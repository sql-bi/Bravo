using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

/// <summary>
/// A visible top-level window of the test process, with a title, on an STA thread of its own with a message loop.
/// The window is positioned off the screen.
/// </summary>
internal sealed class TestWindow : IDisposable
{
    private static readonly TimeSpan s_showTimeout = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource<Form> _shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;

    private TestWindow(string title, bool topMost)
    {
        _thread = new Thread(() => RunMessageLoop(title, topMost)) { IsBackground = true, Name = nameof(TestWindow) };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    /// <param name="title">The window title, which can be empty.</param>
    /// <param name="topMost">Whether the window is above every window that isn't top-most.</param>
    public static async Task<TestWindow> ShowAsync(string title, bool topMost = false)
    {
        var window = new TestWindow(title, topMost);
        _ = await window._shown.Task.WaitAsync(s_showTimeout, TestContext.Current.CancellationToken);

        return window;
    }

    public void Dispose()
    {
        var form = _shown.Task.Result;
        form.BeginInvoke(form.Close);
        _thread.Join();
    }

    private void RunMessageLoop(string title, bool topMost)
    {
        // Keep ShowInTaskbar true. Windows Forms hides the taskbar button by giving the form a hidden owner window,
        // and a window that has an owner isn't a main window.
        using var form = new Form
        {
            Text = title,
            TopMost = topMost,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
        };
        form.Shown += (_, _) => _shown.TrySetResult(form);
        Application.Run(form);
    }
}
