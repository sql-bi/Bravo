namespace Bravo.Api.Files;

/// <summary>
/// The file that the user chose in the Windows dialog that opens a file.
/// </summary>
public sealed record ChosenFile
{
    /// <summary>
    /// The full path of the file. Absent when the user cancelled the dialog, or when the application has no window
    /// to show it in.
    /// </summary>
    public string? Path { get; init; }
}
