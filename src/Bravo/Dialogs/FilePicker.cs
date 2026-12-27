using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core;
using Bravo.Core.Files;
using Bravo.Shell;

namespace Bravo.Dialogs;

internal sealed class FilePicker(MainForm mainForm, IDialogService dialogService) : IFilePicker
{
    private readonly IDialogService _dialogService = dialogService;
    private readonly MainForm _mainForm = mainForm;

    public Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken)
    {
        // The dialog runs a message loop, so the window's thread keeps working while the dialog is open.
        return _mainForm.InvokeAsync(() => ShowOpenDialog(fileType), cancellationToken);
    }

    public Task<string?> PickSaveFileAsync(
        IReadOnlyList<FileType> fileTypes,
        string suggestedName,
        Func<string, Result> validate,
        CancellationToken cancellationToken)
    {
        return _mainForm.InvokeAsync(() => ShowSaveDialog(fileTypes, suggestedName, validate), cancellationToken);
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
                _dialogService.ShowWarning(_mainForm, FilePickerErrors.WrongFileType(dialog.FileName, fileType));
            }
        };

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? dialog.FileName : null;
    }

    private string? ShowSaveDialog(
        IReadOnlyList<FileType> fileTypes,
        string suggestedName,
        Func<string, Result> validate)
    {
        var filters = fileTypes.Select(type => $"{type.Name} file (*{type.Extension})|*{type.Extension}");
        using var dialog = new SaveFileDialog
        {
            // Windows adds the extension by itself. Windows Forms would also add it to a name in quotation marks, but
            // too late to ask before replacing the file.
            AddExtension = false,
            DefaultExt = fileTypes[0].Extension,
            FileName = suggestedName,
            Filter = string.Join('|', filters),
            Title = $"Save {fileTypes[0].Name}",
        };
        dialog.FileOk += (_, e) =>
        {
            var path = GetPath();
            var validation = validate(path);
            if (!validation.IsSuccess)
            {
                e.Cancel = true;
                _dialogService.ShowWarning(_mainForm, validation.Error);

                return;
            }

            // Windows adds the extension and asks before it replaces the file, unless the name is in quotation marks or
            // ends with an extension that Windows knows, as in "Sales.txt".
            if (path != dialog.FileName && File.Exists(path))
            {
                e.Cancel = !ConfirmReplace(path);
            }
        };

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? GetPath() : null;

        string GetPath()
        {
            // The first type is number 1.
            return fileTypes[dialog.FilterIndex - 1].AddExtension(dialog.FileName);
        }
    }

    private bool ConfirmReplace(string path)
    {
        var confirmation = new Confirmation(
            $"Do you want to replace \"{Path.GetFileName(path)}\"?",
            "A file with this name already exists in this folder. Replacing it will overwrite its current contents.",
            "&Replace");

        return _dialogService.Confirm(_mainForm, confirmation);
    }
}
