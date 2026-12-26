using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Files;
using Bravo.Shell;

namespace Bravo.Dialogs;

internal sealed class FilePicker(MainForm mainForm) : IFilePicker
{
    private readonly MainForm _mainForm = mainForm;

    public Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken)
    {
        // The dialog runs a message loop, so the window's thread keeps working while the dialog is open.
        return _mainForm.InvokeAsync(() => ShowOpenDialog(fileType), cancellationToken);
    }

    public Task<string?> PickSaveFileAsync(
        FileType fileType,
        string suggestedName,
        CancellationToken cancellationToken)
    {
        return _mainForm.InvokeAsync(() => ShowSaveDialog(fileType, suggestedName), cancellationToken);
    }

    private string? ShowOpenDialog(FileType fileType)
    {
        // Don't set the initial folder: Windows opens both dialogs in the last folder that the user visited.
        using var dialog = new OpenFileDialog
        {
            Filter = $"{fileType.Name} files (*{fileType.Extension})|*{fileType.Extension}",
            Title = "Open file",
        };
        dialog.FileOk += (_, e) =>
        {
            // The filter only hides the other files. The user can still type the name of one.
            if (!fileType.Matches(dialog.FileName))
            {
                e.Cancel = true;
                ShowWrongType(dialog, fileType);
            }
        };

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? dialog.FileName : null;
    }

    private string? ShowSaveDialog(FileType fileType, string suggestedName)
    {
        using var dialog = new SaveFileDialog
        {
            // Windows adds the extension by itself. Windows Forms would also add it to a name in quotation marks, but
            // too late to ask before replacing the file.
            AddExtension = false,
            DefaultExt = fileType.Extension,
            FileName = suggestedName,
            Filter = $"{fileType.Name} file (*{fileType.Extension})|*{fileType.Extension}",
            Title = $"Save {fileType.Name}",
        };
        dialog.FileOk += (_, e) =>
        {
            // Windows adds the extension and asks before it replaces the file, unless the name is in quotation marks or
            // ends with an extension that Windows knows, as in "Sales.txt".
            var path = fileType.AddExtension(dialog.FileName);
            if (path != dialog.FileName && File.Exists(path))
            {
                e.Cancel = !ConfirmReplace(path);
            }
        };

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? fileType.AddExtension(dialog.FileName) : null;
    }

    private static bool ConfirmReplace(string path)
    {
        // The same question that Windows asks.
        var answer = MessageBox.Show(
            $"{Path.GetFileName(path)} already exists.\nDo you want to replace it?",
            "Confirm Save As",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);

        return answer == DialogResult.Yes;
    }

    private static void ShowWrongType(OpenFileDialog dialog, FileType fileType)
    {
        // Without an owner, a message box belongs to the active window, which here is the file dialog.
        MessageBox.Show(
            $"{Path.GetFileName(dialog.FileName)} isn't a {fileType.Name} file.",
            dialog.Title,
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }
}
