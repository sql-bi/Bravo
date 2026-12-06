using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Files;

/// <summary>
/// Lets the user pick a file on the computer.
/// </summary>
public interface IFilePicker
{
    /// <summary>
    /// Shows the dialog in which the user picks an existing file of the specified type, and completes when the
    /// user closes it. A call that is made while the dialog is shown doesn't show a second dialog, and it
    /// completes with the same result.
    /// </summary>
    /// <param name="fileType">The type of file that the dialog shows.</param>
    /// <param name="cancellationToken">
    /// A token that cancels the call before the dialog is shown. After that, only the user closes the dialog.
    /// </param>
    /// <returns>
    /// The full file path, or <see langword="null"/> if the user canceled the dialog or the application
    /// has no window to show it in.
    /// </returns>
    Task<string?> PickAsync(FileType fileType, CancellationToken cancellationToken);
}
