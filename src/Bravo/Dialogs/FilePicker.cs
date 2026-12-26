using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Files;
using Bravo.Shell;

namespace Bravo.Dialogs;

internal sealed class FilePicker(MainForm mainForm) : IFilePicker
{
    private const string Title = "Open file";

    private readonly MainForm _mainForm = mainForm;

    public Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken)
    {
        // The dialog runs a message loop, so the window's thread keeps working while the dialog is open.
        return _mainForm.InvokeAsync(() => ShowDialog(fileType), cancellationToken);
    }

    private string? ShowDialog(FileType fileType)
    {
        // Don't set the initial folder: Windows opens the dialog in the folder that the user last picked a file from.
        using var dialog = new OpenFileDialog
        {
            Filter = $"{fileType.Name} files (*{fileType.Extension})|*{fileType.Extension}",
            Title = Title,
        };
        dialog.FileOk += (_, e) =>
        {
            // The filter only hides the other files. The user can still type the name of one.
            if (!fileType.Matches(dialog.FileName))
            {
                e.Cancel = true;
                ShowWrongType(dialog.FileName, fileType);
            }
        };

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? dialog.FileName : null;
    }

    private static void ShowWrongType(string path, FileType fileType)
    {
        // Without an owner, a message box belongs to the active window, which here is the file dialog.
        MessageBox.Show(
            $"{Path.GetFileName(path)} isn't a {fileType.Name} file.",
            Title,
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }
}
