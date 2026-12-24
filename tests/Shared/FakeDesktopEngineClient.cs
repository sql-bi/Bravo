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
    /// Makes every extraction wait until it's canceled.
    /// </summary>
    public bool IsFrozen { get; set; }

    public async Task<Result<Dax.Metadata.Model>> GetDaxModelAsync(
        DesktopInstance instance,
        CancellationToken cancellationToken)
    {
        _extractionStarted.TrySetResult();
        if (IsFrozen)
        {
            using var registration = cancellationToken.Register(() => _extractionCanceled.TrySetResult());
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        return DaxModel;
    }

    public Task<bool> HasModelAsync(DesktopInstance instance, CancellationToken cancellationToken)
    {
        return Task.FromResult(HasModel);
    }
}
