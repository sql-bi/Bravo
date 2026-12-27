using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Bravo.Core;
using Bravo.Core.Links;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Bravo.Dialogs;

internal sealed class TaskDialogService : IDialogService
{
    private static readonly BrowserLauncher s_browserLauncher = new();
    // Keep the icon in a field: a task dialog holds only its handle, which is released with the icon.
    private static readonly Icon s_footnoteIcon = CreateFootnoteIcon();

    public bool Confirm(IWin32Window owner, Confirmation confirmation)
    {
        var page = CreateConfirmationPage(confirmation);

        // The first button is the action.
        return ShowDialog(owner, page) == page.Buttons[0];
    }

    public void ShowError(IWin32Window? owner, Error error)
    {
        ShowDialog(owner, CreateErrorPage(error));
    }

    public void ShowFatalError(IWin32Window owner, FatalError error)
    {
        ShowDialog(owner, CreateErrorPage(error));
    }

    public void ShowWarning(IWin32Window owner, Error error)
    {
        ShowDialog(owner, CreateWarningPage(error));
    }

    internal static TaskDialogPage CreateConfirmationPage(Confirmation confirmation)
    {
        var page = CreatePage(TaskDialogIcon.ShieldBlueBar, confirmation.Heading, confirmation.Text);
        page.Buttons.Add(new TaskDialogButton(confirmation.Action));
        page.Buttons.Add(TaskDialogButton.Cancel);
        page.DefaultButton = TaskDialogButton.Cancel;

        return page;
    }

    internal static TaskDialogPage CreateErrorPage(Error error)
    {
        var cause = error.Exception is null ? error.Code : $"{error.Code}, {error.Exception.Message}";
        var page = CreatePage(TaskDialogIcon.ShieldErrorRedBar, error.Message, error.Detail);
        AddDetails(page, cause);
        page.Buttons.Add(TaskDialogButton.Close);
        page.DefaultButton = TaskDialogButton.Close;

        return page;
    }

    internal static TaskDialogPage CreateErrorPage(FatalError error)
    {
        // Windows' guidelines ask for this button instead of Close when an error ends the program.
        var exitButton = new TaskDialogButton("E&xit Bravo");
        var linkButton = error.Link is null ? null : CreateLinkButton(error.Link);
        var page = CreatePage(TaskDialogIcon.ShieldErrorRedBar, error.Heading, error.Text);
        if (linkButton is not null)
        {
            page.Buttons.Add(linkButton);
        }

        AddDetails(page, error.Cause);
        page.Buttons.Add(exitButton);
        page.DefaultButton = linkButton ?? exitButton;

        return page;
    }

    internal static TaskDialogPage CreateWarningPage(Error error)
    {
        var page = CreatePage(TaskDialogIcon.ShieldWarningYellowBar, error.Message, error.Detail);
        page.Buttons.Add(TaskDialogButton.Close);

        return page;
    }

    /// <summary>
    /// Adds the technical details of an error, which are hidden at first, and a button that copies them.
    /// </summary>
    private static void AddDetails(TaskDialogPage page, string cause)
    {
        var details = ErrorDetails.Create(cause);
        page.Expander = new TaskDialogExpander(details)
        {
            CollapsedButtonText = "Show details",
            ExpandedButtonText = "Hide details",
        };

        var copyButton = new TaskDialogButton("&Copy details", allowCloseDialog: false);
        copyButton.Click += (_, _) => CopyDetails(page, details);
        page.Buttons.Add(copyButton);
    }

    private static void CopyDetails(TaskDialogPage page, string details)
    {
        try
        {
            Clipboard.SetText(details);
            page.Footnote!.Text = "The details have been copied to the clipboard.";
        }
        catch (ExternalException)
        {
            page.Footnote!.Text = "The details cannot be copied, because another program is using the clipboard.";
        }
    }

    private static Icon CreateFootnoteIcon()
    {
        using var icon = new Icon(typeof(Program), "Assets.bravo.ico");

        return new Icon(icon, SystemInformation.SmallIconSize);
    }

    /// <summary>
    /// Creates a page with the look that all of Bravo's dialogs share: a colored bar with the heading, and Bravo's name
    /// at the bottom. A task dialog can't show the bar together with Bravo's own icon.
    /// </summary>
    private static TaskDialogPage CreatePage(TaskDialogIcon bar, string heading, string? text)
    {
        return new TaskDialogPage
        {
            // This also lets the user close the dialog with Esc or with the close button in the title bar.
            AllowCancel = true,
            // Without a caption, the dialog shows the executable's file name.
            Caption = Application.ProductName,
            Footnote = new TaskDialogFootnote($"{Application.ProductName} {ThisAssembly.NuGetPackageVersion}")
            {
                Icon = new TaskDialogIcon(s_footnoteIcon),
            },
            Heading = heading,
            Icon = bar,
            // Without this, the dialog is narrow, whatever the length of the text.
            SizeToContent = true,
            Text = text,
        };
    }

    private static TaskDialogButton CreateLinkButton(DialogLink link)
    {
        // Don't use a command link, because a dialog can't show one together with a button that has custom text.
        var button = new TaskDialogButton(link.Text);
        button.Click += (_, _) => OpenLink(button.BoundPage!.BoundDialog!, link);

        return button;
    }

    private static void OpenLink(TaskDialog owner, DialogLink link)
    {
        var result = s_browserLauncher.Launch(link.Address);
        if (!result.IsSuccess)
        {
            ShowDialog(owner, CreateErrorPage(result.Error));
        }
    }

    private static TaskDialogButton ShowDialog(IWin32Window? owner, TaskDialogPage page)
    {
        if (owner is null)
        {
            return TaskDialog.ShowDialog(page);
        }

        // If the owner has a file dialog open, that one must own the new dialog. Otherwise, the user could keep using
        // the file dialog.
        var activeDialog = PInvoke.GetLastActivePopup((HWND)owner.Handle);

        return TaskDialog.ShowDialog(activeDialog, page);
    }
}
