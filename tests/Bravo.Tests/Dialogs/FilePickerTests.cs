using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Startup;
using Bravo.Dialogs;
using Bravo.Tests.Features.AnalyzeModel;
using Bravo.Tests.Shared;
using Bravo.Tests.Shell;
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
                Assert.Equal("Open file", dialog.Title);
                Assert.Equal("PBIX files (*.pbix)", dialog.FileType);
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
                await dialog.ConfirmAsync(notes);
                var message = await dialog.WaitForTaskDialogAsync();
                Assert.Equal("Bravo cannot open this file", message.Heading);
                Assert.Equal(
                    "\"notes.txt\" is not a PBIX file. Choose a file with the .pbix extension.",
                    message.Text);
                await message.ClickAsync("Close");
                await dialog.ConfirmAsync(sales);
            },
            expected: sales);
    }

    /// <summary>
    /// Windows takes only ".json" for the extension of a template package.
    /// </summary>
    [Theory]
    [InlineData("Sales.package.json")]
    [InlineData("Sales.CODE-WORKSPACE")]
    public Task PickFileAsync_AcceptsSeveralTypes(string fileName)
    {
        var settings = CreateFile("settings.json");
        var template = CreateFile(fileName);

        return RunAsync(
            (filePicker, cancellationToken) => filePicker.PickFileAsync(
                [FileType.DateTemplatePackage, FileType.CodeWorkspace],
                cancellationToken),
            async dialog =>
            {
                Assert.Equal(
                    "Bravo template or Visual Studio Code workspace files (*.package.json;*.code-workspace)",
                    dialog.FileType);
                await dialog.ConfirmAsync(settings);
                var message = await dialog.WaitForTaskDialogAsync();
                Assert.Equal(
                    "\"settings.json\" is not a Bravo template or Visual Studio Code workspace file. "
                        + "Choose a file with the .package.json or .code-workspace extension.",
                    message.Text);
                await message.ClickAsync("Close");
                await dialog.ConfirmAsync(template);
            },
            expected: template);
    }

    [Fact]
    public Task PickFileAsync_AcceptsOnlyFileThatExists()
    {
        var sales = CreateFile("Sales.pbix");

        return RunAsync(
            async dialog =>
            {
                await dialog.ConfirmAsync(Path.Combine(_folder.Path, "Missing.pbix"));
                await dialog.CloseMessageAsync();
                await dialog.ConfirmAsync(sales);
            },
            expected: sales);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales.2024")]
    public Task PickSaveFileAsync_SuggestsName(string suggestedName)
    {
        // The dialog shows the extension only if File Explorer does.
        string[] shownNames = [suggestedName, $"{suggestedName}.vpax"];

        return RunSaveAsync(
            async dialog =>
            {
                Assert.Equal("Save VPAX", dialog.Title);
                Assert.Equal("VPAX file (*.vpax)", dialog.FileType);
                Assert.Contains(dialog.FileName, shownNames);
                await dialog.CancelAsync();
            },
            expected: null,
            suggestedName);
    }

    [Theory]
    [InlineData("Sales.VPAX", "Sales.VPAX")]
    [InlineData("Sales.txt", "Sales.txt.vpax")]
    [InlineData("Sales.ovpax", "Sales.ovpax.vpax")]
    public Task PickSaveFileAsync_AddsExtension(string typedName, string fileName)
    {
        return RunSaveAsync(
            dialog => dialog.ConfirmAsync(Path.Combine(_folder.Path, typedName)),
            expected: Path.Combine(_folder.Path, fileName));
    }

    [Theory]
    [InlineData("Sales", "", "Sales.vpax")]
    [InlineData("Sales.2024", "", "Sales.2024.vpax")]
    [InlineData("Sales.txt", "", "Sales.txt.vpax")]
    [InlineData("Sales", "\"", "Sales.vpax")] // Windows adds no extension to a name in quotation marks
    public Task PickSaveFileAsync_AsksBeforeReplacingFile(string name, string quote, string fileName)
    {
        var existingFile = CreateFile(fileName);
        var typedPath = $"{quote}{Path.Combine(_folder.Path, name)}{quote}";

        return RunSaveAsync(
            async dialog =>
            {
                await dialog.ConfirmAsync(typedPath);
                var question = await dialog.WaitForTaskDialogAsync();
                Assert.Equal($"Do you want to replace \"{fileName}\"?", question.Heading);
                await question.ClickAsync("Cancel");
                await dialog.ConfirmAsync(typedPath);
                // The close button in the title bar and Esc mean Cancel too.
                await dialog.CloseMessageAsync();
                await dialog.ConfirmAsync(typedPath);
                question = await dialog.WaitForTaskDialogAsync();
                await question.ClickAsync("Replace");
            },
            expected: existingFile);
    }

    [Fact]
    public Task PickSaveFileAsync_DoesNotAskAboutFileThatItLeavesAlone()
    {
        var otherFile = CreateFile("Sales.txt");

        return RunSaveAsync(
            dialog => dialog.ConfirmAsync(otherFile),
            expected: Path.Combine(_folder.Path, "Sales.txt.vpax"));
    }

    [Fact]
    public Task PickSaveFileAsync_ReturnsNullWhenWindowClosesDuringQuestion() => UIThread.RunAsync(async () =>
    {
        var existingFile = CreateFile("Sales.vpax");
        using var window = _fixture.CreateWindow();
        window.Show();
        var handle = window.Handle;
        var filePicker = new FilePicker(window, new TaskDialogService());
        var picking = PickSaveFileAsync(filePicker, "Sales", TestContext.Current.CancellationToken);
        await Task.Run(async () =>
        {
            var dialog = await FileDialogWindow.WaitAsync(handle);
            await dialog.ConfirmAsync(existingFile);
            await dialog.WaitForTaskDialogAsync();
        });

        window.Close();

        Assert.Null(await picking.WithTimeout());
    });

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales.2024")]
    public Task PickSaveFileAsync_SuggestsNameForTypeThatUserChose(string suggestedName)
    {
        // The dialog shows the extension only if File Explorer does.
        string[] shownNames = [suggestedName, $"{suggestedName}.ovpax"];

        return RunSaveAsync(
            async dialog =>
            {
                dialog.SelectFileType(index: 1);
                Assert.Equal("Obfuscated VPAX file (*.ovpax)", dialog.FileType);
                Assert.Contains(dialog.FileName, shownNames);
                await dialog.CancelAsync();
            },
            expected: null,
            suggestedName);
    }

    [Theory]
    [InlineData("Sales.OVPAX", "Sales.OVPAX")]
    [InlineData("Sales", "Sales.ovpax", "\"")]
    [InlineData("Sales.vpax", "Sales.vpax.ovpax")]
    [InlineData("Sales.txt", "Sales.txt.ovpax")]
    public Task PickSaveFileAsync_AddsExtensionOfTypeThatUserChose(string typedName, string fileName, string quote = "")
    {
        return RunSaveAsync(
            async dialog =>
            {
                dialog.SelectFileType(index: 1);
                await dialog.ConfirmAsync($"{quote}{Path.Combine(_folder.Path, typedName)}{quote}");
            },
            expected: Path.Combine(_folder.Path, fileName));
    }

    [Fact]
    public Task PickSaveFileAsync_KeepsDialogOpenForRefusedName()
    {
        CreateFile("Refused.ovpax");
        var existingFile = CreateFile("Sales.ovpax");

        return RunSaveAsync(
            async dialog =>
            {
                dialog.SelectFileType(index: 1);
                await dialog.ConfirmAsync(Path.Combine(_folder.Path, "Refused"));
                var message = await dialog.WaitForTaskDialogAsync();
                Assert.Equal("This name is taken", message.Heading);
                Assert.Equal("Choose another name.", message.Text);
                await message.ClickAsync("Close");
                Assert.Equal("Obfuscated VPAX file (*.ovpax)", dialog.FileType);
                await dialog.ConfirmAsync(Path.Combine(_folder.Path, "Sales"));
                var question = await dialog.WaitForTaskDialogAsync();
                await question.ClickAsync("Replace");
            },
            expected: existingFile);
    }

    [Fact]
    public Task PickSaveFolderAsync_ReturnsFolderWithoutQuestionIfNothingIsReplaced()
    {
        CreateFile("Other.csv");

        return RunFolderAsync(
            (dialog, _) => dialog.ConfirmFolderAsync(_folder.Path),
            folder =>
            {
                Assert.Equal(_folder.Path, folder?.Path);
                Assert.Empty(folder!.FilesToReplace);
            });
    }

    [Fact]
    public Task PickSaveFolderAsync_AsksOnceBeforeReplacingFiles()
    {
        CreateFile("Sales.csv");
        CreateFile("PRODUCTS.csv");

        return RunFolderAsync(
            async (dialog, window) =>
            {
                await dialog.ConfirmFolderAsync(_folder.Path);
                var question = await TaskDialogWindow.WaitAsync(window);
                Assert.Equal("Do you want to replace 2 files?", question.Heading);
                await question.ClickAsync("Replace");
            },
            folder => Assert.Equal(["Sales.csv", "Products.csv"], folder?.FilesToReplace));
    }

    [Fact]
    public Task PickSaveFolderAsync_ReturnsNullWhenUserKeepsFiles()
    {
        CreateFile("Sales.csv");

        return RunFolderAsync(
            async (dialog, window) =>
            {
                await dialog.ConfirmFolderAsync(_folder.Path);
                var question = await TaskDialogWindow.WaitAsync(window);
                Assert.Equal("Do you want to replace \"Sales.csv\"?", question.Heading);
                await question.ClickAsync("Cancel");
            },
            Assert.Null);
    }

    [Fact]
    public Task PickSaveFolderAsync_ReturnsNullWhenUserCancels()
    {
        return RunFolderAsync((dialog, _) => dialog.CancelAsync(), Assert.Null);
    }

    [Fact]
    public void CreateReplaceConfirmation_ListsFiles()
    {
        var confirmation = FilePicker.CreateReplaceConfirmation(["Sales.csv", "Products.csv"]);

        Assert.Equal("Do you want to replace 2 files?", confirmation.Heading);
        Assert.EndsWith("their current contents.\n\nSales.csv\nProducts.csv", confirmation.Text);
    }

    [Fact]
    public void CreateReplaceConfirmation_CountsFilesThatDoNotFit()
    {
        var fileNames = Enumerable.Range(1, 5000).Select(number => $"Table {number}.csv").ToArray();

        var confirmation = FilePicker.CreateReplaceConfirmation(fileNames);

        Assert.Equal("Do you want to replace 5000 files?", confirmation.Heading);
        Assert.EndsWith("\nTable 500.csv\nand 4500 more", confirmation.Text);
    }

    [Fact]
    public Task PickFileAsync_KeepsWindowWorking()
    {
        return RunWithLaterStartAsync(
            (filePicker, cancellationToken) => filePicker.PickFileAsync([FileType.Pbix], cancellationToken));
    }

    [Fact]
    public Task PickSaveFileAsync_KeepsWindowWorking()
    {
        return RunWithLaterStartAsync(
            (filePicker, cancellationToken) => PickSaveFileAsync(filePicker, "Sales", cancellationToken));
    }

    /// <summary>
    /// Opens a dialog, and starts Bravo again with a report while the dialog is open.
    /// </summary>
    private static Task RunWithLaterStartAsync(
        Func<FilePicker, CancellationToken, Task<string?>> pick) => UIThread.RunAsync(async () =>
    {
        var sales = new DesktopInstance(100, 1000, 50000, "Sales");
        await using var fixture = await MainFormFixture.StartAsync(
            instanceDiscovery: new FakeDesktopInstanceDiscovery(sales),
            engineClient: new FakeDesktopEngineClient());
        using var window = fixture.CreateWindow();
        var webView = await window.ShowHomePageAsync();
        var handle = window.Handle;
        var picking = pick(new FilePicker(window, new TaskDialogService()), TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitAsync(handle));

        fixture.Start(new CommandLineArguments(sales.Server, "Sales"));

        await webView.WaitForModelAsync();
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

    private Task RunAsync(Func<FileDialogWindow, Task> test, string? expected)
    {
        return RunAsync(
            (filePicker, cancellationToken) => filePicker.PickFileAsync([FileType.Pbix], cancellationToken),
            test,
            expected);
    }

    private static Task<string?> PickSaveFileAsync(
        FilePicker filePicker,
        string suggestedName,
        CancellationToken cancellationToken)
    {
        return filePicker.PickSaveFileAsync(
            [FileType.Vpax, FileType.ObfuscatedVpax],
            suggestedName,
            Validate,
            cancellationToken);
    }

    private static Result Validate(string path)
    {
        return Path.GetFileName(path) == "Refused.ovpax"
            ? new Error("test/refused-name", "This name is taken") { Detail = "Choose another name." }
            : Result.Success;
    }

    private Task RunSaveAsync(Func<FileDialogWindow, Task> test, string? expected, string suggestedName = "Sales")
    {
        return RunAsync(
            (filePicker, cancellationToken) => PickSaveFileAsync(filePicker, suggestedName, cancellationToken),
            test,
            expected);
    }

    /// <summary>
    /// Opens the dialog for a folder where to save "Sales.csv", "Products.csv" and "Customers.csv".
    /// </summary>
    private Task RunFolderAsync(
        Func<FileDialogWindow, nint, Task> test,
        Action<SaveFolder?> assert) => UIThread.RunAsync(async () =>
    {
        Application.EnableVisualStyles();
        using var window = _fixture.CreateWindow();
        window.Show();
        var handle = window.Handle;
        var filePicker = new FilePicker(window, new TaskDialogService());

        var picking = filePicker.PickSaveFolderAsync(
            ["Sales.csv", "Products.csv", "Customers.csv"],
            TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitForFolderDialogAsync(handle));
        await Task.Run(() => test(dialog, handle));

        assert(await picking.WithTimeout());
    });

    private Task RunAsync(
        Func<FilePicker, CancellationToken, Task<string?>> pick,
        Func<FileDialogWindow, Task> test,
        string? expected) => UIThread.RunAsync(async () =>
    {
        Application.EnableVisualStyles();
        using var window = _fixture.CreateWindow();
        window.Show();
        var handle = window.Handle;

        var picking = pick(new FilePicker(window, new TaskDialogService()), TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitAsync(handle));
        await Task.Run(() => test(dialog));

        Assert.Equal(expected, await picking.WithTimeout());
    });
}
