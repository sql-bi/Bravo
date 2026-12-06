using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Files;
using Windows.Win32.Foundation;

namespace Bravo.Desktop.Files;

/// <summary>
/// Lets the user pick a file in the Windows Open dialog, which the main form owns.
/// </summary>
internal sealed class FilePicker : IFilePicker
{
    private readonly MainFormDispatcher _dispatcher;
    private readonly Func<nint, string, string?> _showDialog;
    private readonly Lock _lock = new();

    // The call whose dialog is open, or the last call that completed.
    private Task<string?>? _pick;

    public FilePicker(MainFormDispatcher dispatcher)
        : this(dispatcher, ShowDialog)
    {
    }

    // A test passes a function that stands in for the dialog. The function takes the owner window handle and
    // the filter, and it returns null if the user cancels.
    internal FilePicker(MainFormDispatcher dispatcher, Func<nint, string, string?> showDialog)
    {
        _dispatcher = dispatcher;
        _showDialog = showDialog;
    }

    public Task<string?> PickAsync(FileType fileType, CancellationToken cancellationToken)
    {
        var filter = GetFilter(fileType);
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<string?>(cancellationToken);
        }

        lock (_lock)
        {
            // Show one dialog at a time. A call that is made while the dialog is open gets that dialog's
            // result.
            if (_pick is null || _pick.IsCompleted)
            {
                _pick = PickAsync(filter);
            }

            return _pick;
        }
    }

    // Returns the filter for the specified file type, in the format of FileDialog.Filter.
    private static string GetFilter(FileType fileType)
    {
        // The dialog shows the description in English, whatever the web UI language is.
        return fileType switch
        {
            FileType.PowerBIDesktopFile => "PBIX files (*.pbix)|*.pbix",
            _ => throw new ArgumentOutOfRangeException(nameof(fileType), fileType, "The file type is not supported."),
        };
    }

    // The method takes no cancellation token, because the dialog can't be closed from code.
    private async Task<string?> PickAsync(string filter)
    {
        var ownerHandle = await _dispatcher.GetWindowHandleAsync(CancellationToken.None).ConfigureAwait(false);
        if (ownerHandle is null)
        {
            // The application has no main form to own the dialog.
            return null;
        }

        // The dialog blocks the thread that shows it until the user closes it. Show it on a thread of its
        // own, so that the UI thread keeps processing messages and the main form can still close, for example
        // when an installer asks the application to exit. The dialog requires a single-threaded apartment. The
        // thread is a background thread, which doesn't keep the process running.
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(_showDialog(ownerHandle.Value, filter));
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = nameof(FilePicker),
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return await completion.Task.ConfigureAwait(false);
    }

    // Returns null if the user canceled the dialog.
    private static string? ShowDialog(nint ownerHandle, string filter)
    {
        // Don't set InitialDirectory. Windows Forms passes it to IFileDialog::SetFolder, which overrides the
        // folder that Windows remembers for the application, and Microsoft recommends against that.
        // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifiledialog-setfolder
        // RestoreDirectory makes the dialog leave the current directory of the process unchanged.
        using var dialog = new OpenFileDialog
        {
            Filter = filter,
            RestoreDirectory = true,
        };

        try
        {
            return dialog.ShowDialog(new OwnerWindow(ownerHandle)) == DialogResult.OK ? dialog.FileName : null;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == (int)WIN32_ERROR.ERROR_INVALID_HANDLE)
        {
            // The main form closed before the dialog was shown.
            return null;
        }
    }

    // Control.FromHandle can't be used here, because a control's Handle property must be read on the thread
    // that created the control.
    private sealed class OwnerWindow(nint handle) : IWin32Window
    {
        public nint Handle { get; } = handle;
    }
}
