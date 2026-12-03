namespace Bravo.Core.Files;

/// <summary>
/// The kinds of file that the user can choose in the dialog that opens a file.
/// </summary>
public enum FileType
{
    // The members start at 1, so that default(FileType), the value of an unassigned field, is not a valid type.

    /// <summary>
    /// A Power BI Desktop file, with the extension <c>.pbix</c>.
    /// </summary>
    PowerBIDesktopFile = 1,
}
