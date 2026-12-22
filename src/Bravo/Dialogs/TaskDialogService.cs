using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace Bravo.Dialogs;

internal sealed class TaskDialogService : IDialogService
{
    public void ShowFatalError(IWin32Window owner, FatalError error)
    {
        TaskDialog.ShowDialog(owner, CreatePage(error));
    }

    internal static TaskDialogPage CreatePage(FatalError error)
    {
        var page = new TaskDialogPage
        {
            // Also lets Esc and the close button in the title bar close the dialog.
            AllowCancel = true,
            // Without a caption, the dialog shows the executable's file name.
            Caption = Application.ProductName,
            Heading = error.Heading,
            Icon = TaskDialogIcon.Error,
            Text = error.Text,
        };
        if (error.Link is not null)
        {
            page.Buttons.Add(CreateLinkButton(error.Link));
        }

        // Windows' guidelines ask for this button instead of Close when an error ends the program.
        page.Buttons.Add(new TaskDialogButton("Exit Bravo"));

        return page;
    }

    private static TaskDialogButton CreateLinkButton(DialogLink link)
    {
        // Not a command link: a dialog can't show one together with a button that has a text of its own.
        var button = new TaskDialogButton(link.Text);
        button.Click += (_, _) => OpenInBrowser(link.Address);

        return button;
    }

    private static void OpenInBrowser(Uri address)
    {
        var startInfo = new ProcessStartInfo(address.AbsoluteUri)
        {
            UseShellExecute = true,
        };

        Process.Start(startInfo)?.Dispose();
    }
}
