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
            // Windows adds the extension of the type that the user chose. Windows Forms would add the default one to a
            // name in quotation marks, whatever the type.
            AddExtension = false,
            DefaultExt = fileTypes[0].Extension,
            FileName = suggestedName,
            Filter = string.Join('|', filters),
            // Bravo asks instead. Windows would ask before the path is validated, and would miss the names that Bravo
            // completes later: those in quotation marks, or with an extension that Windows knows, as in "Sales.txt".
            OverwritePrompt = false,
            Title = $"Save {fileTypes[0].Name}",
        };
        dialog.FileOk += (_, e) => e.Cancel = !ConfirmPath(GetPath(), validate);

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? GetPath() : null;

        string GetPath()
        {
            // The first type is number 1.
            return fileTypes[dialog.FilterIndex - 1].AddExtension(dialog.FileName);
        }
    }

    /// <summary>
    /// Validates the path that the user chose, and asks before replacing an existing file.
    /// </summary>
    private bool ConfirmPath(string path, Func<string, Result> validate)
    {
        var validation = validate(path);
        if (!validation.IsSuccess)
        {
            _dialogService.ShowWarning(_mainForm, validation.Error);

            return false;
        }

        return !File.Exists(path) || ConfirmReplace(path);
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
