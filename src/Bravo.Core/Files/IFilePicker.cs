using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Files;

/// <summary>
/// Lets the user choose a file to open, or where to save files. This is an interface because the dialogs belong to the
/// UI toolkit and wait for a person to answer them.
/// </summary>
internal interface IFilePicker
{
    /// <summary>
    /// Asks the user for an existing file of one of the given types. Returns its path, or <see langword="null"/> if the
    /// user cancels. Canceling the call doesn't close a dialog that is already open.
    /// </summary>
    Task<string?> PickFileAsync(IReadOnlyList<FileType> fileTypes, CancellationToken cancellationToken);

    /// <summary>
    /// Asks the user where to save a file and which of the given types to use. Returns the path, which always has the
    /// extension of the type that the user chose, or <see langword="null"/> if the user cancels. If the file exists,
    /// the user has agreed to replace it. Canceling the call doesn't close a dialog that is already open.
    /// </summary>
    /// <param name="fileTypes">The types that the user can choose from. The first one is the default.</param>
    /// <param name="suggestedName">The name that the dialog suggests, without an extension.</param>
    /// <param name="validate">
    /// Checks the path that the user chose. If it returns an error, the dialog shows its message and stays open.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    Task<string?> PickSaveFileAsync(
        IReadOnlyList<FileType> fileTypes,
        string suggestedName,
        Func<string, Result> validate,
        CancellationToken cancellationToken);

    /// <summary>
    /// Asks the user where to save files with the given names. If the folder already has some of them, asks once
    /// whether to replace them all. Returns <see langword="null"/> if the user cancels either dialog. Canceling the
    /// call doesn't close a dialog that is already open.
    /// </summary>
    Task<SaveFolder?> PickSaveFolderAsync(IReadOnlyList<string> fileNames, CancellationToken cancellationToken);
}
