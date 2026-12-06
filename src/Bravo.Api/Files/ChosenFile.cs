namespace Bravo.Api.Files;

/// <summary>
/// The file that the user chose in the Windows Open dialog.
/// </summary>
public sealed record ChosenFile
{
    /// <summary>
    /// The full file path. It's omitted if the user canceled the dialog or the application has no window
    /// to show it in.
    /// </summary>
    public string? Path { get; init; }
}
