using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Diagnostics;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Sends the unexpected exceptions of the host as telemetry while a policy or the user setting enables
/// telemetry, and follows the user setting while the host runs.
/// </summary>
/// <remarks>
/// When telemetry is disabled, it disposes the pipeline and deletes the telemetry store, so the items that wait
/// there are never sent. When telemetry is enabled, it creates a new pipeline.
/// </remarks>
internal sealed partial class HostExceptionTelemetry : IExceptionTelemetry, IHostedService, IDisposable
{
    // Shorter than HostOptions.ShutdownTimeout, which AddDesktopLifetime sets to 5 seconds.
    private static readonly TimeSpan s_flushTimeout = TimeSpan.FromSeconds(3);

    private readonly TelemetryOptions _options;
    private readonly Func<ITelemetryPipeline> _createPipeline;
    private readonly TelemetryContext _context;
    private readonly ApplicationPolicies _policies;
    private readonly IUserSettingsStore _settings;
    private readonly ILogger<HostExceptionTelemetry> _logger;

    private readonly Lazy<PersonalNames> _personalNames;

    private readonly Lock _gate = new();
    private bool? _isOn;
    private bool _isStopped;
    private ITelemetryPipeline? _pipeline;

    /// <summary>
    /// <paramref name="createPipeline"/> is called each time telemetry is enabled, and only in a build that has a
    /// connection string.
    /// </summary>
    /// <remarks>
    /// <paramref name="personalNames"/> is called once, when the first exception is sent, so a run that sends no
    /// exception does not read the names.
    /// </remarks>
    public HostExceptionTelemetry(
        TelemetryOptions options,
        Func<ITelemetryPipeline> createPipeline,
        TelemetryContext context,
        ApplicationPolicies policies,
        IUserSettingsStore settings,
        Func<PersonalNames> personalNames,
        ILogger<HostExceptionTelemetry> logger)
    {
        _options = options;
        _createPipeline = createPipeline;
        _context = context;
        _policies = policies;
        _settings = settings;
        _personalNames = new Lazy<PersonalNames>(personalNames);
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_options.ConnectionString is null)
        {
            LogNoDestination();
            return Task.CompletedTask;
        }

        _settings.Changed += OnSettingsChanged;
        Apply();

        return Task.CompletedTask;
    }

    public void Track(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        try
        {
            if (Volatile.Read(ref _pipeline) is null)
            {
                return;
            }

            // The item is created outside the lock: reading the debug symbols and redacting the texts takes time,
            // and inside the lock it would delay a settings change and the stop of the host.
            var chain = ExceptionChain.Create(exception, _personalNames.Value);
            var item = ExceptionTelemetryFactory.Create(chain, _context, HostLogger.GetTraceId(Activity.Current));
            lock (_gate)
            {
                _pipeline?.Send(item);
            }
        }
        catch (Exception failure)
        {
            LogNotSent(failure);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (Stop() is { } pipeline)
        {
            await FlushAsync(pipeline, cancellationToken).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        // A host that failed to start is disposed without a call to StopAsync: flush here too, so the items that
        // the channel holds are sent or saved in the telemetry store. The flush runs on a thread pool thread, as
        // the stop of the host does in DesktopHost.Run: the disposing thread can be the UI thread, and the awaited
        // tasks must not resume on it.
        if (Stop() is { } pipeline)
        {
            Task.Run(() => FlushAsync(pipeline, CancellationToken.None)).GetAwaiter().GetResult();
        }

        lock (_gate)
        {
            _pipeline?.Dispose();
            _pipeline = null;
        }
    }

    /// <summary>
    /// Returns the pipeline to flush, on the first call only.
    /// </summary>
    private ITelemetryPipeline? Stop()
    {
        _settings.Changed -= OnSettingsChanged;

        lock (_gate)
        {
            if (_isStopped)
            {
                return null;
            }

            // From now on a settings change no longer creates or disposes the pipeline (Apply checks _isStopped): a
            // Changed handler that is still running would otherwise dispose the pipeline while it is flushed. The
            // next start applies the changed setting.
            _isStopped = true;
            return _pipeline;
        }
    }

    /// <summary>
    /// Waits until the items that the channel holds are sent or saved in the telemetry store.
    /// </summary>
    private async Task FlushAsync(ITelemetryPipeline pipeline, CancellationToken cancellationToken)
    {
        // Without this flush the items are lost: on .NET, ServerTelemetryChannel saves nothing when it is disposed
        // or when the process exits. TelemetryClient.Flush() is not enough: it does not wait until the items are
        // sent or saved.
        if (!await pipeline.FlushAsync(s_flushTimeout, cancellationToken).ConfigureAwait(false))
        {
            LogNotKept();
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // IUserSettingsStore.ReplaceAsync raises Changed before it completes: the new consent is applied before
        // PUT /options responds to the web UI.
        Apply();
    }

    private void Apply()
    {
        var consent = TelemetryConsent.Of(_policies, _settings.Current);
        lock (_gate)
        {
            if (_isStopped || consent.IsGiven == _isOn)
            {
                return;
            }

            _isOn = consent.IsGiven;
            if (consent.IsGiven)
            {
                TurnOn(consent.Source);
            }
            else
            {
                TurnOff(consent.Source);
            }
        }
    }

    private void TurnOn(TelemetryConsentSource source)
    {
        try
        {
            // A new pipeline also sends the items that an earlier run left in the telemetry store.
            _pipeline = _createPipeline();
            LogOn(source);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogNotStarted(exception, _options.StorageFolder);
        }
    }

    /// <summary>
    /// Disposes the pipeline and deletes the telemetry store with the items that wait in it: from now on nothing is
    /// sent.
    /// </summary>
    private void TurnOff(TelemetryConsentSource source)
    {
        _pipeline?.Dispose();
        _pipeline = null;
        LogOff(source);

        try
        {
            TelemetryPipeline.DeleteStore(_options.StorageFolder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogStoreNotDeleted(exception, _options.StorageFolder);
        }
    }
}
