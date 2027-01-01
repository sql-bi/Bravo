using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Files;

/// <summary>
/// An implementation of <see cref="IFilePicker"/> that acts as if the user always canceled. Use it where there's no
/// window to show a dialog.
/// </summary>
internal sealed class NullFilePicker : IFilePicker
{
    public Task<string?> PickFileAsync(IReadOnlyList<FileType> fileTypes, CancellationToken cancellationToken)
    {
        return Task.FromResult<string?>(null);
    }

    public Task<string?> PickSaveFileAsync(
        IReadOnlyList<FileType> fileTypes,
        string suggestedName,
        Func<string, Result> validate,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<string?>(null);
    }

    public Task<SaveFolder?> PickSaveFolderAsync(
        IReadOnlyList<string> fileNames,
        CancellationToken cancellationToken)
    {
        return Task.FromResult<SaveFolder?>(null);
    }
}
