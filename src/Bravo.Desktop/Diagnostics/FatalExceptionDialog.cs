using System;
using System.Windows.Forms;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The message box that the crashing process itself shows when the crash reporter cannot show the crash: no crash
/// report was written, or the reporter did not start.
/// </summary>
internal static class FatalExceptionDialog
{
    /// <summary>
    /// Shows the message box for <paramref name="exception"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="reportPath"/> is the path of the crash report, or <see langword="null"/> if none was
    /// written.
    /// </remarks>
    public static void Show(Exception exception, string? reportPath)
    {
        _ = MessageBox.Show(
            CreateText(exception, reportPath), Product.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }

    internal static string CreateText(Exception exception, string? reportPath)
    {
        var separator = Environment.NewLine + Environment.NewLine;
        var text = $"{Product.Name} met an unexpected error and has to close.{separator}"
            + $"{exception.GetType().FullName}: {exception.Message}";
        return reportPath is null ? text : $"{text}{separator}The details are in {reportPath}.";
    }
}
