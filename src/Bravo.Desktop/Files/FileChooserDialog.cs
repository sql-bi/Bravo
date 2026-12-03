using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Files;
using Bravo.Desktop.Shell;

namespace Bravo.Desktop.Files;

/// <summary>
/// Asks the user for a file with the Windows dialog that opens a file, shown as a modal dialog of the main window.
/// </summary>
internal sealed class FileChooserDialog(MainWindowDispatcher dispatcher) : IFileChooser
{
    private readonly MainWindowDispatcher _dispatcher = dispatcher;

    public Task<string?> ChooseAsync(FileType type, CancellationToken cancellationToken)
    {
        var filter = GetFilter(type);

        // Run on the UI thread of the main window, which owns the dialog. If the application has no window, the
        // dialog is not shown and the result is null.
        return _dispatcher.RunAsync(windowHandle => Show(windowHandle, filter), cancellationToken);
    }

    /// <summary>
    /// Returns the filter of the dialog for <paramref name="type"/>, in the format of
    /// <see cref="FileDialog.Filter"/>.
    /// </summary>
    internal static string GetFilter(FileType type)
    {
        // The text of the filter is the one of 1.0.x. It is not localized: the dialog shows it in English whatever
        // the language of the user interface.
        return type switch
        {
            FileType.PowerBIDesktopFile => "PBIX files (*.pbix)|*.pbix",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "The dialog has no filter for this type."),
        };
    }

    private static string? Show(nint windowHandle, string filter)
    {
        // No InitialDirectory: Windows Forms passes it to IFileDialog::SetFolder, which overrides the folder that
        // Windows remembers for the application, and Microsoft recommends against it
        // (https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifiledialog-setfolder).
        // Without it, the dialog opens in the folder that Windows remembers. RestoreDirectory sets FOS_NOCHANGEDIR,
        // so that the dialog leaves the current directory of the process as it was.
        using var dialog = new OpenFileDialog
        {
            Filter = filter,
            RestoreDirectory = true,
        };

        var owner = Control.FromHandle(windowHandle);
        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return null;
        }

        return dialog.FileName;
    }
}
