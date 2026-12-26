using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Files;

/// <summary>
/// Lets the user pick a file. This is an interface because the dialog belongs to the UI toolkit and waits for a person
/// to answer it.
/// </summary>
internal interface IFilePicker
{
    /// <summary>
    /// Asks the user for an existing file of the given type. Returns its path, or <see langword="null"/> if the user
    /// cancels. Canceling the call doesn't close a dialog that is already open.
    /// </summary>
    Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken);
}
