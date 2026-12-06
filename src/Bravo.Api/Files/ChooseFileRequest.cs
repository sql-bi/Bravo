using Bravo.Core.Files;

namespace Bravo.Api.Files;

/// <summary>
/// A request to let the user choose a file in the Windows Open dialog.
/// </summary>
public sealed record ChooseFileRequest
{
    /// <summary>
    /// The type of file that the dialog shows. The user can choose only an existing file of this type.
    /// </summary>
    public required FileType Type { get; init; }
}
