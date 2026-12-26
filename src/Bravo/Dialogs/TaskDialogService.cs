using System;
using System.Diagnostics;
using System.Windows.Forms;
using Bravo.Core;

namespace Bravo.Dialogs;

internal sealed class TaskDialogService : IDialogService
{
    public void ShowError(Error error)
    {
        TaskDialog.ShowDialog(CreatePage(error));
    }

    public void ShowFatalError(IWin32Window owner, FatalError error)
    {
        TaskDialog.ShowDialog(owner, CreatePage(error));
    }

    internal static TaskDialogPage CreatePage(Error error)
    {
        var page = CreateErrorPage(error.Message, error.Detail);
        page.Buttons.Add(TaskDialogButton.Close);

        return page;
    }

    internal static TaskDialogPage CreatePage(FatalError error)
    {
        var page = CreateErrorPage(error.Heading, error.Text);
        if (error.Link is not null)
        {
            page.Buttons.Add(CreateLinkButton(error.Link));
        }

        // Windows' guidelines ask for this button instead of Close when an error ends the program.
        page.Buttons.Add(new TaskDialogButton("Exit Bravo"));

        return page;
    }

    private static TaskDialogPage CreateErrorPage(string heading, string? text)
    {
        return new TaskDialogPage
        {
            // This also lets the user close the dialog with Esc or with the close button in the title bar.
            AllowCancel = true,
            // Without a caption, the dialog shows the executable's file name.
            Caption = Application.ProductName,
            Heading = heading,
            Icon = TaskDialogIcon.Error,
            Text = text,
        };
    }

    private static TaskDialogButton CreateLinkButton(DialogLink link)
    {
        // Don't use a command link, because a dialog can't show one together with a button that has custom text.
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
