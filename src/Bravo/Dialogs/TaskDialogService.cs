using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace Bravo.Dialogs;

internal sealed class TaskDialogService : IDialogService
{
    public void ShowError(IWin32Window owner, string heading, string text)
    {
        TaskDialog.ShowDialog(owner, CreateErrorPage(heading, text));
    }

    public void ShowError(IWin32Window owner, string heading, string text, string linkText, Uri linkAddress)
    {
        var link = new TaskDialogCommandLinkButton(linkText);
        var page = CreateErrorPage(heading, text);
        page.Buttons.Insert(0, link);

        if (TaskDialog.ShowDialog(owner, page) == link)
        {
            var startInfo = new ProcessStartInfo(linkAddress.AbsoluteUri)
            {
                UseShellExecute = true,
            };

            Process.Start(startInfo)?.Dispose();
        }
    }

    private static TaskDialogPage CreateErrorPage(string heading, string text)
    {
        return new TaskDialogPage
        {
            // Also lets Esc and the close button in the title bar close the dialog.
            AllowCancel = true,
            Buttons = { TaskDialogButton.Close },
            // Without a caption, the dialog shows the executable's file name.
            Caption = Application.ProductName,
            Heading = heading,
            Icon = TaskDialogIcon.Error,
            Text = text,
        };
    }
}
