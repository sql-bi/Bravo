using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Dialogs;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
using Bravo.Tests.WebView;
using Xunit;

namespace Bravo.Tests.Dialogs;

public sealed class FilePickerTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>, IDisposable
{
    private readonly MainFormFixture _fixture = fixture;
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public Task PickFileAsync_ReturnsNullWhenUserCancels()
    {
        return RunAsync(
            async dialog =>
            {
                Assert.Equal("PBIX files (*.pbix)", dialog.FileTypes);
                await dialog.CancelAsync();
            },
            expected: null);
    }

    [Fact]
    public Task PickFileAsync_AcceptsOnlyFilesOfType()
    {
        var notes = CreateFile("notes.txt");
        var sales = CreateFile("Sales.PBIX");

        return RunAsync(
            async dialog =>
            {
                await dialog.OpenAsync(notes);
                Assert.Equal("notes.txt isn't a PBIX file.", await dialog.ReadMessageAsync());
                await dialog.CloseMessageAsync();
                await dialog.OpenAsync(sales);
            },
            expected: sales);
    }

    [Fact]
    public Task PickFileAsync_AcceptsOnlyFileThatExists()
    {
        var sales = CreateFile("Sales.pbix");

        return RunAsync(
            async dialog =>
            {
                await dialog.OpenAsync(Path.Combine(_folder.Path, "Missing.pbix"));
                await dialog.CloseMessageAsync();
                await dialog.OpenAsync(sales);
            },
            expected: sales);
    }

    [Fact]
    public Task PickFileAsync_KeepsWindowWorking() => UIThread.RunAsync(async () =>
    {
        var sales = new DesktopInstance(100, 1000, 50000, "Sales");
        await using var fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: new FakeDesktopInstanceDiscovery(sales),
            engineClient: new FakeDesktopEngineClient());
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        var handle = window.Handle;
        var picking = new FilePicker(window).PickFileAsync(FileType.Pbix, TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitAsync(handle));

        fixture.Start(new CommandLineArguments(sales.Server, "Sales"));

        await webView.WaitUntilAsync("document.querySelector('.analyze-model .tabulator-row') !== null");
        Assert.False(picking.IsCompleted);
        await Task.Run(dialog.CancelAsync);
        await picking.WithTimeout();
    });

    private string CreateFile(string name)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllText(path, "");

        return path;
    }

    private Task RunAsync(Func<FileDialogWindow, Task> test, string? expected) => UIThread.RunAsync(async () =>
    {
        Application.EnableVisualStyles();
        using var window = _fixture.CreateWindow();
        window.Show();
        var handle = window.Handle;

        var picking = new FilePicker(window).PickFileAsync(FileType.Pbix, TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitAsync(handle));
        Assert.Equal("Open file", dialog.Title);
        await Task.Run(() => test(dialog));

        Assert.Equal(expected, await picking.WithTimeout());
    });
}
