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
    public Task CreatePage_OffersOnlyToCloseErrorWithoutWindow() => UIThread.RunAsync(() =>
    {
        var error = new Error("code", "Message")
        {
            Detail = "Detail",
        };

        var page = TaskDialogService.CreatePage(error);
        ShowAndClose(page);

        Assert.Equal("Message", page.Heading);
        Assert.Equal("Detail", page.Text);
        Assert.Equal([TaskDialogButton.Close], page.Buttons);

        return Task.CompletedTask;
    });

    [Fact]
    public Task CreatePage_OffersOnlyToExitForErrorWithoutLink() => UIThread.RunAsync(() =>
    {
        var error = new FatalError("Heading", "Text");

        var page = TaskDialogService.CreatePage(error);
        ShowAndClose(page);

        Assert.Equal(["Exit Bravo"], page.Buttons.Select(button => button.Text));

        return Task.CompletedTask;
    });

    [Fact]
    public Task CreatePage_OffersLinkBeforeExit() => UIThread.RunAsync(() =>
    {
        var error = new FatalError("Heading", "Text")
        {
            Link = new DialogLink("Open the link", new Uri("https://example.com/")),
        };

        var page = TaskDialogService.CreatePage(error);
        ShowAndClose(page);

        Assert.Equal(["Open the link", "Exit Bravo"], page.Buttons.Select(button => button.Text));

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
