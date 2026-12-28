using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Bravo.Core.Files;

internal static class FileErrors
{
    public static Error FolderNotFound { get; } = new("files/folder-not-found", "The folder no longer exists.");

    public static Error FolderOpenFailed(Win32Exception exception)
    {
        return new("files/folder-open-failed", "Windows can't open the folder.", exception)
        {
            // .NET adds the paths of the folder and of the working directory to the message.
            Detail = Marshal.GetPInvokeErrorMessage(exception.NativeErrorCode),
        };
    }
}
