using System;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Telemetry;
using Bravo.Platform.Windows.SingleInstance;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Bravo.Platform.Windows.Tests.SingleInstance;

/// <summary>
/// Owns the instance and runs a <see cref="HandOverListener"/>, as the first process does, until it is disposed.
/// </summary>
internal sealed class RunningListener : IAsyncDisposable
{
    private readonly OwnedInstance _owner;
    private readonly CancellationTokenSource _stop = new();

    public RunningListener(
        InstanceNames names,
        SingleInstanceOptions options,
        IHandOverReceiver receiver,
        ILogger<HandOverListener>? logger = null,
        IExceptionTelemetry? telemetry = null)
    {
        _owner = new OwnedInstance(names);

        var listener = new HandOverListener(
            _owner.Ownership,
            options,
            receiver,
            TimeProvider.System,
            telemetry ?? Substitute.For<IExceptionTelemetry>(),
            logger ?? NullLogger<HandOverListener>.Instance);
        Completion = Task.Run(() => listener.RunAsync(_stop.Token));
    }

    /// <summary>
    /// Completes when the listener has stopped listening.
    /// </summary>
    public Task Completion { get; }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await Completion;

        _stop.Dispose();
        _owner.Dispose();
    }
}
