using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core;
using Bravo.Dialogs;
using Xunit;

namespace Bravo.Tests.Dialogs;

public sealed class TaskDialogServiceTests
{
    [Fact]
    public Task CreateConfirmationPage_OffersActionBeforeCancel() => UIThread.RunAsync(() =>
    {
        var confirmation = new Confirmation("Heading", "Text", "Go ahead");

        var page = TaskDialogService.CreateConfirmationPage(confirmation);
        ShowAndClose(page);

        Assert.Equal("Go ahead", page.Buttons[0].Text);
        Assert.Equal(TaskDialogButton.Cancel, page.Buttons[1]);
        Assert.Equal(TaskDialogButton.Cancel, page.DefaultButton);

        return Task.CompletedTask;
    });

    [Fact]
    public Task CreateErrorPage_OffersToCopyDetailsAndClose() => UIThread.RunAsync(() =>
    {
        var error = new Error("code", "Message")
        {
            Detail = "Detail",
        };

        var page = TaskDialogService.CreateErrorPage(error);
        ShowAndClose(page);

        Assert.Equal("Message", page.Heading);
        Assert.Equal("Detail", page.Text);
        Assert.Equal("&Copy details", page.Buttons[0].Text);
        Assert.Equal(TaskDialogButton.Close, page.Buttons[1]);
        Assert.Equal(TaskDialogButton.Close, page.DefaultButton);
        Assert.EndsWith("Error: code", page.Expander?.Text);

        return Task.CompletedTask;
    });

    [Fact]
    public Task CreateErrorPage_OffersToCopyDetailsAndExitForFatalError() => UIThread.RunAsync(() =>
    {
        var error = new FatalError("Heading", "Text", "Cause");

        var page = TaskDialogService.CreateErrorPage(error);
        ShowAndClose(page);

        Assert.Equal(["&Copy details", "E&xit Bravo"], page.Buttons.Select(button => button.Text));
        Assert.Equal("E&xit Bravo", page.DefaultButton?.Text);
        Assert.EndsWith("Error: Cause", page.Expander?.Text);

        return Task.CompletedTask;
    });

    [Fact]
    public Task CreateErrorPage_OffersLinkFirst() => UIThread.RunAsync(() =>
    {
        var error = new FatalError("Heading", "Text", "Cause")
        {
            Link = new DialogLink("Open the link", new Uri("https://example.com/")),
        };

        var page = TaskDialogService.CreateErrorPage(error);
        ShowAndClose(page);

        Assert.Equal(["Open the link", "&Copy details", "E&xit Bravo"], page.Buttons.Select(button => button.Text));
        Assert.Equal("Open the link", page.DefaultButton?.Text);

        return Task.CompletedTask;
    });

    [Fact]
    public Task CreateErrorPage_ShowsWhyLinkCannotBeOpened() => UIThread.RunAsync(async () =>
    {
        var error = new FatalError("Heading", "Text", "Cause")
        {
            // Bravo opens only the links to its own sites, so this one never opens a browser.
            Link = new DialogLink("Open the link", new Uri("https://example.com/")),
        };
        var page = TaskDialogService.CreateErrorPage(error);
        Task<string>? heading = null;
        page.Created += (_, _) =>
        {
            var dialog = page.BoundDialog!.Handle;
            heading = Task.Run(() => ReadHeadingAndCloseAsync(dialog));
            page.Buttons[0].PerformClick();
        };

        Application.EnableVisualStyles();
        TaskDialog.ShowDialog(page);

        Assert.Equal("Bravo does not open links to this site", await heading!);

        static async Task<string> ReadHeadingAndCloseAsync(nint owner)
        {
            var message = await TaskDialogWindow.WaitAsync(owner);
            var heading = message.Heading;
            await message.ClickAsync("Close");

            return heading;
        }
    });

    [Fact]
    public Task CreateWarningPage_OffersOnlyToClose() => UIThread.RunAsync(() =>
    {
        var error = new Error("code", "Message")
        {
            Detail = "Detail",
        };

        var page = TaskDialogService.CreateWarningPage(error);
        ShowAndClose(page);

        Assert.Equal("Message", page.Heading);
        Assert.Equal("Detail", page.Text);
        Assert.Equal([TaskDialogButton.Close], page.Buttons);
        Assert.Null(page.Expander?.Text);

        return Task.CompletedTask;
    });

    /// <summary>
    /// Shows the page for real, because only then does Windows Forms check that a dialog can have all its buttons
    /// together.
    /// </summary>
    private static void ShowAndClose(TaskDialogPage page)
    {
        // A task dialog needs visual styles, which Bravo turns on when it starts.
        Application.EnableVisualStyles();
        page.Created += (_, _) => page.BoundDialog!.Close();
        TaskDialog.ShowDialog(page);
    }
}
