using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop.Interop;

/// <summary>
/// A visible top-level window of the test process, with a title, on a thread of its own with a message loop.
/// It is shown outside the screen.
/// </summary>
internal sealed class TitledWindow : IDisposable
{
    private readonly TaskCompletionSource<Form> _shown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Thread _thread;

    private TitledWindow(string title)
    {
        _thread = new Thread(() => RunMessageLoop(title)) { IsBackground = true, Name = nameof(TitledWindow) };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public static async Task<TitledWindow> ShowAsync(string title, CancellationToken cancellationToken)
    {
        var window = new TitledWindow(title);
        _ = await window._shown.Task.WaitAsync(cancellationToken);

        return window;
    }

    public void Dispose()
    {
        if (_shown.Task.IsCompletedSuccessfully)
        {
            var form = _shown.Task.Result;
            form.BeginInvoke(form.Close);
        }

        _thread.Join();
    }

    private void RunMessageLoop(string title)
    {
        // ShowInTaskbar stays true: Windows Forms hides the taskbar button of a form by giving it a hidden owner
        // window, and a window with an owner is not a main window.
        using var form = new Form
        {
            Text = title,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000),
        };
        form.Shown += (_, _) => _shown.TrySetResult(form);
        Application.Run(form);
    }
}
