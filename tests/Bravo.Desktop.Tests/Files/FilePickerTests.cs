using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Desktop.Files;
using Xunit;

namespace Bravo.Desktop.Tests.Files;

/// <summary>
/// No test shows the Windows Open dialog. A function that the test passes stands in for it.
/// </summary>
public sealed class FilePickerTests : IDisposable
{
    private const string Path = @"C:\Reports\Sales.pbix";

    private readonly FakeMainForm _mainForm = new();
    private readonly MainFormDispatcher _dispatcher = new();
    private readonly FakeDialog _dialog = new();

    public FilePickerTests()
    {
        _dispatcher.Attach(_mainForm);
    }

    public void Dispose()
    {
        _dialog.Dispose();
        _mainForm.Dispose();
    }

    [Fact]
    public async Task PickAsync_ValueThatIsNotAFileType_ThrowsWithoutShowingTheDialog()
    {
        var picker = new FilePicker(_dispatcher, _dialog.Show);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => picker.PickAsync(default, TestContext.Current.CancellationToken));

        Assert.Equal(0, _dialog.ShowCount);
    }

    [Fact]
    public async Task PickAsync_NoMainForm_ReturnsNullWithoutShowingTheDialog()
    {
        var picker = new FilePicker(new MainFormDispatcher(), _dialog.Show);

        var path = await picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);

        Assert.Null(path);
        Assert.Equal(0, _dialog.ShowCount);
    }

    [Fact]
    public async Task PickAsync_UserPicksAFile_ShowsOnlyPbixFilesAndReturnsThePath()
    {
        (nint OwnerHandle, string Filter)? shown = null;
        var picker = new FilePicker(_dispatcher, (ownerHandle, filter) =>
        {
            shown = (ownerHandle, filter);
            return Path;
        });

        var path = await picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);

        Assert.Equal(Path, path);
        Assert.Equal((FakeMainForm.Handle, "PBIX files (*.pbix)|*.pbix"), shown);
    }

    [Fact]
    public async Task PickAsync_UserCancelsTheDialog_ReturnsNull()
    {
        var picker = new FilePicker(_dispatcher, (_, _) => null);

        var path = await picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);

        Assert.Null(path);
    }

    // The dialog blocks its thread until the user closes it, so it must not run on the request thread
    // or on the UI thread. The Windows Open dialog requires a single-threaded apartment.
    [Fact]
    public async Task PickAsync_AnyRequest_ShowsTheDialogOnAnStaThreadOfItsOwn()
    {
        (int ThreadId, ApartmentState Apartment, bool IsBackground, bool IsThreadPoolThread)? dialogThread = null;
        var picker = new FilePicker(_dispatcher, (_, _) =>
        {
            var thread = Thread.CurrentThread;
            dialogThread = (thread.ManagedThreadId, thread.GetApartmentState(), thread.IsBackground, thread.IsThreadPoolThread);
            return Path;
        });

        _ = await picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);

        Assert.NotNull(dialogThread);
        Assert.NotEqual(Environment.CurrentManagedThreadId, dialogThread.Value.ThreadId);
        Assert.Equal(ApartmentState.STA, dialogThread.Value.Apartment);
        Assert.True(dialogThread.Value.IsBackground);
        Assert.False(dialogThread.Value.IsThreadPoolThread);
    }

    [Fact]
    public async Task PickAsync_RequestWhileTheDialogIsOpen_GetsTheSameResultWithoutASecondDialog()
    {
        var picker = new FilePicker(_dispatcher, _dialog.Show);
        var first = picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);
        await _dialog.Opened.WaitAsync(TestContext.Current.CancellationToken);

        var second = picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);
        _dialog.Close();

        Assert.Equal(Path, await first);
        Assert.Equal(Path, await second);
        Assert.Equal(1, _dialog.ShowCount);
    }

    [Fact]
    public async Task PickAsync_RequestAfterTheDialogCloses_ShowsTheDialogAgain()
    {
        _dialog.Close();
        var picker = new FilePicker(_dispatcher, _dialog.Show);

        _ = await picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);
        _ = await picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken);

        Assert.Equal(2, _dialog.ShowCount);
    }

    // The dialog can't be closed from code, so an aborted request leaves it open, and the call completes when
    // the user closes it.
    [Fact]
    public async Task PickAsync_RequestCanceledWhileTheDialogIsOpen_CompletesWhenTheUserClosesTheDialog()
    {
        using var cancellation = new CancellationTokenSource();
        var picker = new FilePicker(_dispatcher, _dialog.Show);
        var picking = picker.PickAsync(FileType.PowerBIDesktopFile, cancellation.Token);
        await _dialog.Opened.WaitAsync(TestContext.Current.CancellationToken);

        await cancellation.CancelAsync();
        Assert.False(picking.IsCompleted);
        _dialog.Close();

        Assert.Equal(Path, await picking);
    }

    [Fact]
    public async Task PickAsync_RequestAlreadyCanceled_IsCanceledWithoutShowingTheDialog()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var picker = new FilePicker(_dispatcher, _dialog.Show);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => picker.PickAsync(FileType.PowerBIDesktopFile, cancellation.Token));

        Assert.Equal(0, _dialog.ShowCount);
    }

    [Fact]
    public async Task PickAsync_DialogThrows_ThrowsTheSameException()
    {
        var picker = new FilePicker(_dispatcher, (_, _) => throw new InvalidOperationException("The dialog failed."));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => picker.PickAsync(FileType.PowerBIDesktopFile, TestContext.Current.CancellationToken));

        Assert.Equal("The dialog failed.", exception.Message);
    }

    /// <summary>
    /// Stands in for the Windows Open dialog. Like the dialog, it blocks the thread that shows it until it's
    /// closed, and then it returns the path that the user picked.
    /// </summary>
    private sealed class FakeDialog : IDisposable
    {
        private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ManualResetEventSlim _closed = new();
        private int _showCount;

        /// <summary>
        /// Gets a task that completes when the dialog is shown for the first time.
        /// </summary>
        public Task Opened => _opened.Task;

        public int ShowCount => Volatile.Read(ref _showCount);

        public string? Show(nint ownerHandle, string filter)
        {
            Interlocked.Increment(ref _showCount);
            _opened.TrySetResult();

            if (!_closed.Wait(TimeSpan.FromSeconds(30)))
            {
                throw new TimeoutException("Nothing closed the dialog.");
            }

            return Path;
        }

        /// <summary>
        /// Closes the dialog, as a user does after picking a file. A dialog that is shown later closes at once.
        /// </summary>
        public void Close()
        {
            _closed.Set();
        }

        public void Dispose()
        {
            _closed.Dispose();
        }
    }
}
