using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.PowerBI.Desktop;

namespace Bravo.Tests.Shared;

/// <summary>
/// Stands in for the engines of Power BI Desktop. Every engine has the same model.
/// </summary>
internal sealed class FakeDesktopEngineClient : IDesktopEngineClient
{
    private readonly TaskCompletionSource _extractionCanceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _extractionStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// What an extraction returns. A test can replace it, as if the user changed the report.
    /// </summary>
    public Result<Dax.Metadata.Model> DaxModel { get; set; } = SampleDaxModel.Create();

    public Task ExtractionCanceled => _extractionCanceled.Task;

    public Task ExtractionStarted => _extractionStarted.Task;

    public bool HasModel { get; set; } = true;

    /// <summary>
    /// The instances whose engine doesn't answer until a test removes them from this list.
    /// </summary>
    public IReadOnlyList<DesktopInstance> FrozenInstances { get; set; } = [];

    public async Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        _extractionStarted.TrySetResult();
        using var registration = cancellationToken.Register(() => _extractionCanceled.TrySetResult());
        await WaitWhileFrozenAsync(instance, cancellationToken);

        return DaxModel;
    }

    public async Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        await WaitWhileFrozenAsync(instance, cancellationToken);

        return HasModel;
    }

    private async Task WaitWhileFrozenAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        while (FrozenInstances.Contains(instance))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
        }
    }
}
