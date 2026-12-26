using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Files;

/// <summary>
/// Lets the user choose a file to open, or where to save one. This is an interface because the dialogs belong to the UI
/// toolkit and wait for a person to answer them.
/// </summary>
internal interface IFilePicker
{
    /// <summary>
    /// Asks the user for an existing file of the given type. Returns its path, or <see langword="null"/> if the user
    /// cancels. Canceling the call doesn't close a dialog that is already open.
    /// </summary>
    Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken);

    /// <summary>
    /// Asks the user where to save a file of the given type. Returns its path, which always has the extension of that
    /// type, or <see langword="null"/> if the user cancels. If the file exists, the user has agreed to replace it.
    /// Canceling the call doesn't close a dialog that is already open.
    /// </summary>
    Task<string?> PickSaveFileAsync(FileType fileType, string suggestedName, CancellationToken cancellationToken);
}
