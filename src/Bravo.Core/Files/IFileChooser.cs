using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Files;

public interface IFileChooser
{
    /// <summary>
    /// Shows the dialog in which the user chooses an existing file of <paramref name="type"/>, and completes when
    /// the user closes it.
    /// </summary>
    /// <returns>
    /// The full path of the file, or <see langword="null"/> if the user chose none: the user cancelled the dialog,
    /// or the application has no window to show it in.
    /// </returns>
    Task<string?> ChooseAsync(FileType type, CancellationToken cancellationToken);
}
