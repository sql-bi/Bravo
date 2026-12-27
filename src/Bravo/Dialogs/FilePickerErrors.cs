using System.IO;
using Bravo.Core;
using Bravo.Core.Files;

namespace Bravo.Dialogs;

/// <summary>
/// Defines the errors that the file picker itself detects. The user sees them in a native dialog, never on the page.
/// </summary>
internal static class FilePickerErrors
{
    public static Error WrongFileType(string path, FileType fileType)
    {
        return new("file-picker/wrong-file-type", "Bravo cannot open this file")
        {
            Detail = $"\"{Path.GetFileName(path)}\" is not a {fileType.Name} file. Choose a file with the "
                + $"{fileType.Extension} extension.",
        };
    }
}
