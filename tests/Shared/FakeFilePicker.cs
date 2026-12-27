using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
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

    public IReadOnlyList<FileType> FileTypes { get; private set; } = [];

    public string? SuggestedName { get; private set; }

    public Task Opened => _opened.Task;

    /// <summary>
    /// Gets the check that the save dialog runs on the path that the user chose.
    /// </summary>
    public Func<string, Result>? Validate { get; private set; }

    public Task<string?> PickFileAsync(FileType fileType, CancellationToken cancellationToken)
    {
        return PickAsync([fileType], cancellationToken);
    }

    public Task<string?> PickSaveFileAsync(
        IReadOnlyList<FileType> fileTypes,
        string suggestedName,
        Func<string, Result> validate,
        CancellationToken cancellationToken)
    {
        SuggestedName = suggestedName;
        Validate = validate;

        return PickAsync(fileTypes, cancellationToken);
    }

    /// <summary>
    /// Closes the dialog, as if the user had picked a file or, if the path is <see langword="null"/>, canceled.
    /// </summary>
    public void Close(string? path)
    {
        _path.SetResult(path);
    }

    private Task<string?> PickAsync(IReadOnlyList<FileType> fileTypes, CancellationToken cancellationToken)
    {
        FileTypes = fileTypes;
        Interlocked.Increment(ref _count);
        _opened.TrySetResult();

        return _path.Task.WaitAsync(cancellationToken);
    }
}
