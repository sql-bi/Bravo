namespace Bravo.Core.Files;

// The OpenAPI document doesn't include enum member summaries, so the summary below describes each value.
/// <summary>
/// The type of file that the user can choose in the Windows Open dialog. <c>PowerBIDesktopFile</c> is a Power BI
/// Desktop file, which has the <c>.pbix</c> extension.
/// </summary>
public enum FileType
{
    // The members start at 1, so that the default value of the enum isn't a valid file type.
    PowerBIDesktopFile = 1,
}
