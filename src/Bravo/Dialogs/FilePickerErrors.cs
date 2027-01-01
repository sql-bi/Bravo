using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bravo.Core;
using Bravo.Core.Files;

namespace Bravo.Dialogs;

/// <summary>
/// Defines the errors that the file picker itself detects. The user sees them in a native dialog, never on the page.
/// </summary>
internal static class FilePickerErrors
{
    public static Error WrongFileType(string path, IReadOnlyList<FileType> fileTypes)
    {
        var names = string.Join(" or ", fileTypes.Select(type => type.Name));
        var extensions = string.Join(" or ", fileTypes.Select(type => type.Extension));

        return new("file-picker/wrong-file-type", "Bravo cannot open this file")
        {
            Detail = $"\"{Path.GetFileName(path)}\" is not a {names} file. Choose a file with the "
                + $"{extensions} extension.",
        };
    }
}
