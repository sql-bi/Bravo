using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Bravo.Core.Files;

internal static class FileErrors
{
    public static Error FileNotFound { get; } = new("files/file-not-found", "The file no longer exists.");

    public static Error FolderNotFound { get; } = new("files/folder-not-found", "The folder no longer exists.");

    public static Error FileOpenFailed(Win32Exception exception)
    {
        return new("files/file-open-failed", "Windows can't open the file.", exception)
        {
            Detail = GetReason(exception),
        };
    }

    public static Error FolderOpenFailed(Win32Exception exception)
    {
        return new("files/folder-open-failed", "Windows can't open the folder.", exception)
        {
            Detail = GetReason(exception),
        };
    }

    private static string GetReason(Win32Exception exception)
    {
        // .NET adds the paths of the file and of the working directory to the message.
        return Marshal.GetPInvokeErrorMessage(exception.NativeErrorCode);
    }
}
