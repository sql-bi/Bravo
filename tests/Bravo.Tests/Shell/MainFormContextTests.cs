using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Core.Files;
using Bravo.Core.Startup;
using Bravo.Dialogs;
using Bravo.Platform.Windows.SingleInstance;
using Bravo.Shell;
using Bravo.Tests.Dialogs;
using Bravo.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Windows.Win32;
using Windows.Win32.Foundation;
using Xunit;

namespace Bravo.Tests.Shell;

public sealed class MainFormContextTests(MainFormFixture fixture) : IClassFixture<MainFormFixture>, IDisposable
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    private readonly string _applicationId = $"Bravo.Tests.{Guid.NewGuid():N}";
    private readonly MainFormFixture _fixture = fixture;
    private readonly StartupQueue _startups = new();
    private ApplicationInstance? _instance;

    public void Dispose()
    {
        _instance?.Dispose();
    }

    [Fact]
    public Task Show_HandlesLaterStart() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        using var context = await CreateContextAsync(window);
        window.Show();
        window.WindowState = FormWindowState.Minimized;

        var hasReplaced = await StartOtherAsync(["--server=localhost:50000", "--database=Sales"]);

        Assert.False(hasReplaced);
        Assert.Equal(FormWindowState.Normal, window.WindowState);
        var request = await _startups.DequeueAsync(TestContext.Current.CancellationToken).AsTask().WithTimeout();
        Assert.Equal("localhost:50000", request.Arguments.Server);
        Assert.Equal("Sales", request.Arguments.Database);
    });

    [Fact]
    public Task Show_HandlesLaterStartWhileFileDialogIsOpen() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        using var context = await CreateContextAsync(window);
        window.Show();
        var handle = window.Handle;
        var filePicker = new FilePicker(window, new TaskDialogService());
        var picking = filePicker.PickFileAsync([FileType.Pbix], TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitAsync(handle));

        var hasReplaced = await StartOtherAsync(["--server=localhost:50000", "--database=Sales"]);

        Assert.False(hasReplaced);
        await _startups.DequeueAsync(TestContext.Current.CancellationToken).AsTask().WithTimeout();
        // Bravo comes to the foreground with this popup in front of its window.
        Assert.Equal(dialog.Handle, (nint)PInvoke.GetLastActivePopup((HWND)handle));
        await Task.Run(dialog.CancelAsync);
        await picking.WithTimeout();
    });

    [Fact]
    public Task Show_HandlesLaterStartWhileMessageIsOpenOverFileDialog() => UIThread.RunAsync(async () =>
    {
        using var folder = new TemporaryFolder();
        var notes = Path.Combine(folder.Path, "notes.txt");
        File.WriteAllText(notes, "");
        using var window = _fixture.CreateWindow();
        using var context = await CreateContextAsync(window);
        window.Show();
        var handle = window.Handle;
        var filePicker = new FilePicker(window, new TaskDialogService());
        var picking = filePicker.PickFileAsync([FileType.Pbix], TestContext.Current.CancellationToken);
        var dialog = await Task.Run(() => FileDialogWindow.WaitAsync(handle));
        await Task.Run(() => dialog.ConfirmAsync(notes));
        var message = await Task.Run(dialog.WaitForTaskDialogAsync);

        var hasReplaced = await StartOtherAsync(["--server=localhost:50000", "--database=Sales"]);

        Assert.False(hasReplaced);
        await _startups.DequeueAsync(TestContext.Current.CancellationToken).AsTask().WithTimeout();
        Assert.Equal(message.Handle, (nint)PInvoke.GetLastActivePopup((HWND)handle));
        await Task.Run(() => message.ClickAsync("Close"));
        await Task.Run(dialog.CancelAsync);
        await picking.WithTimeout();
    });

    [Fact]
    public Task Close_LetsLaterStartReplaceInstance() => UIThread.RunAsync(async () =>
    {
        using var window = _fixture.CreateWindow();
        using var context = await CreateContextAsync(window);
        window.Show();
        window.Close();

        var start = StartOtherAsync([]);
        await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
        var hasWaited = !start.IsCompleted;
        _instance!.Dispose();

        var hasReplaced = await start;
        Assert.True(hasWaited);
        Assert.True(hasReplaced);
    });

    private async Task<MainFormContext> CreateContextAsync(MainForm window)
    {
        _instance = new ApplicationInstance(_applicationId);
        await _instance.RegisterOrRedirectAsync([], s_timeout);

        return new MainFormContext(window, _instance, _startups, NullLogger<MainFormContext>.Instance);
    }

    /// <summary>
    /// Returns whether the other instance has become the current one.
    /// </summary>
    private Task<bool> StartOtherAsync(string[] args)
    {
        return Task.Run(async () =>
        {
            using var other = new ApplicationInstance(_applicationId);
            var result = await other.RegisterOrRedirectAsync(args, s_timeout);
            Assert.True(result.IsSuccess);

            return other.IsCurrent;
        });
    }
}
