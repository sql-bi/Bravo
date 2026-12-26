using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the native dialog. The dialog stays open until the test picks a file or cancels it.
/// </summary>
internal sealed class FakeFilePicker : IFilePicker
{
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<string?> _path = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _count;

    public int Count => _count;

    public FileType? FileType { get; private set; }

    public string? SuggestedName { get; private set; }

    public Task Opened => _opened.Task;

    public Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken)
    {
        FileType = fileType;
        Interlocked.Increment(ref _count);
        _opened.TrySetResult();

        return _path.Task.WaitAsync(cancellationToken);
    }

    public Task<string?> PickSaveFileAsync(
        FileType fileType,
        string suggestedName,
        CancellationToken cancellationToken)
    {
        SuggestedName = suggestedName;

        return PickFileAsync(fileType, cancellationToken);
    }

    /// <summary>
    /// Closes the dialog, as if the user had picked a file or, if the path is <see langword="null"/>, canceled.
    /// </summary>
    public void Close(string? path)
    {
        _path.SetResult(path);
    }
}
