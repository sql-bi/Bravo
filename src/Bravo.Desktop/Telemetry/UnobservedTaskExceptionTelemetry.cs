using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Diagnostics;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Sends unobserved task exceptions as telemetry while the host runs.
/// </summary>
/// <remarks>
/// <see cref="UnobservedTaskExceptionLog"/> logs them from before the host starts until after it stops: an
/// exception that the runtime raises before the host starts or after it stops is logged but not sent.
/// </remarks>
internal sealed class UnobservedTaskExceptionTelemetry(IExceptionTelemetry telemetry) : IHostedService
{
    private readonly IExceptionTelemetry _telemetry = telemetry;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        return Task.CompletedTask;
    }

    internal void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        // The runtime raises the event on the finalizer thread, which must not block: the exception is sent from a
        // thread pool thread. An exception raised while the host stops can therefore reach the pipeline after
        // HostExceptionTelemetry has flushed it, and may then never be sent.
        ThreadPool.QueueUserWorkItem(
            static state => state.Telemetry.Track(state.Exception), (Telemetry: _telemetry, e.Exception), preferLocal: false);
    }
}
