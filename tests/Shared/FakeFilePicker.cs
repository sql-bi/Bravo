using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Files;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the native dialogs. A dialog stays open until the test picks a file or a folder, or cancels it.
/// </summary>
internal sealed class FakeFilePicker : IFilePicker
{
    private readonly TaskCompletionSource _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<string?> _path = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _count;

    public int Count => _count;

    /// <summary>
    /// Gets the names of the files that the dialog for a folder asks about.
    /// </summary>
    public IReadOnlyList<string> FileNames { get; private set; } = [];

    public IReadOnlyList<FileType> FileTypes { get; private set; } = [];

    public string? SuggestedName { get; private set; }

    public Task Opened => _opened.Task;

    /// <summary>
    /// Gets the check that the save dialog runs on the path that the user chose.
    /// </summary>
    public Func<string, Result>? Validate { get; private set; }

    public Task<string?> PickFileAsync(IReadOnlyList<FileType> fileTypes, CancellationToken cancellationToken)
    {
        return PickAsync(fileTypes, cancellationToken);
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

    public async Task<SaveFolder?> PickSaveFolderAsync(
        IReadOnlyList<string> fileNames,
        CancellationToken cancellationToken)
    {
        FileNames = fileNames;
        var path = await PickAsync([], cancellationToken);

        return path is null ? null : new SaveFolder(path, []);
    }

    /// <summary>
    /// Closes the dialog, as if the user had picked that path or, if the path is <see langword="null"/>, canceled.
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
