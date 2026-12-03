using Bravo.Core.Files;

namespace Bravo.Api.Files;

/// <summary>
/// A request to ask the user for a file in the Windows dialog that opens a file.
/// </summary>
public sealed record ChooseFileRequest
{
    /// <summary>
    /// The kind of file that the dialog shows: the user can choose only an existing file of this kind.
    /// </summary>
    public required FileType Type { get; init; }
}
