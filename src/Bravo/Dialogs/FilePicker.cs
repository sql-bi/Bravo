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
    // With thousands of names, a task dialog is taller than Windows can draw, and its buttons end up off the screen.
    private const int MaxListedNames = 500;

    private readonly IDialogService _dialogService = dialogService;
    private readonly MainForm _mainForm = mainForm;

    public Task<string?> PickFileAsync(IReadOnlyList<FileType> fileTypes, CancellationToken cancellationToken)
    {
        // The dialog runs a message loop, so the window's thread keeps working while the dialog is open.
        return _mainForm.InvokeAsync(() => ShowOpenDialog(fileTypes), cancellationToken);
    }

    public Task<string?> PickSaveFileAsync(
        IReadOnlyList<FileType> fileTypes,
        string suggestedName,
        Func<string, Result> validate,
        CancellationToken cancellationToken)
    {
        return _mainForm.InvokeAsync(() => ShowSaveDialog(fileTypes, suggestedName, validate), cancellationToken);
    }

    public Task<SaveFolder?> PickSaveFolderAsync(IReadOnlyList<string> fileNames, CancellationToken cancellationToken)
    {
        return _mainForm.InvokeAsync(() => ShowFolderDialog(fileNames), cancellationToken);
    }

    internal static Confirmation CreateReplaceConfirmation(IReadOnlyList<string> fileNames)
    {
        if (fileNames.Count == 1)
        {
            return new Confirmation(
                $"Do you want to replace \"{fileNames[0]}\"?",
                "A file with this name already exists in this folder. Replacing it will overwrite its current contents.",
                "&Replace");
        }

        var lines = fileNames.Take(MaxListedNames);
        if (fileNames.Count > MaxListedNames)
        {
            lines = lines.Append($"and {fileNames.Count - MaxListedNames} more");
        }

        return new Confirmation(
            $"Do you want to replace {fileNames.Count} files?",
            "These files already exist in this folder. Replacing them will overwrite their current contents."
                + $"\n\n{string.Join('\n', lines)}",
            "&Replace");
    }

    private string? ShowOpenDialog(IReadOnlyList<FileType> fileTypes)
    {
        var names = string.Join(" or ", fileTypes.Select(type => type.Name));
        var patterns = string.Join(';', fileTypes.Select(type => $"*{type.Extension}"));
        // Don't set the initial folder: Windows opens both dialogs in the last folder that the user visited.
        using var dialog = new OpenFileDialog
        {
            Filter = $"{names} files ({patterns})|{patterns}",
            Title = "Open file",
        };
        dialog.FileOk += (_, e) =>
        {
            // The filter only hides the other files. The user can still type the name of one.
            if (!fileTypes.Any(type => type.Matches(dialog.FileName)))
            {
                e.Cancel = true;
                _dialogService.ShowWarning(_mainForm, FilePickerErrors.WrongFileType(dialog.FileName, fileTypes));
            }
        };

        return dialog.ShowDialog(_mainForm) == DialogResult.OK ? dialog.FileName : null;
    }

    private SaveFolder? ShowFolderDialog(IReadOnlyList<string> fileNames)
    {
        using var dialog = new FolderBrowserDialog();
        if (dialog.ShowDialog(_mainForm) != DialogResult.OK)
        {
            return null;
        }

        var folder = dialog.SelectedPath;
        var existingFiles = fileNames.Where(name => File.Exists(Path.Combine(folder, name))).ToArray();

        var canSave = existingFiles.Length == 0 || ConfirmReplace(existingFiles);

        return canSave ? new SaveFolder(folder, existingFiles) : null;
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

        return !File.Exists(path) || ConfirmReplace([Path.GetFileName(path)]);
    }

    private bool ConfirmReplace(IReadOnlyList<string> fileNames)
    {
        return _dialogService.Confirm(_mainForm, CreateReplaceConfirmation(fileNames));
    }
}
