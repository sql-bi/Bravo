using System;
using System.Runtime.InteropServices;
using Bravo.Core;
using Microsoft.Web.WebView2.Core;

namespace Bravo.Dialogs;

/// <summary>
/// Creates the technical details of an error, which the user can copy to report the problem.
/// </summary>
internal static class ErrorDetails
{
    public static string Create(string cause)
    {
        string[] lines =
        [
            $"Bravo: {ThisAssembly.NuGetPackageVersion} ({RuntimeInformation.ProcessArchitecture})",
            $"Windows: {Environment.OSVersion.Version}",
            $"WebView2 Runtime: {GetWebView2Version()}",
            $"Error: {cause}",
        ];

        return string.Join(Environment.NewLine, lines);
    }

    private static string GetWebView2Version()
    {
        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        // This can fail in other ways too, if the runtime is damaged.
        catch (Exception exception)
        {
            return exception is WebView2RuntimeNotFoundException ? "not installed" : exception.Message;
        }
    }
}
