using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bravo.Desktop.Telemetry;

/// <summary>
/// Sends telemetry to Application Insights while telemetry is enabled, and follows the user setting while the
/// host is running.
/// </summary>
/// <remarks>
/// <para>
/// When telemetry is disabled, the client disposes the pipeline and deletes the storage directory, so the
/// items that are waiting there are never sent. When telemetry is enabled, the client creates a new pipeline.
/// </para>
/// <para>
/// The client starts before every hosted service starts and stops after every hosted service has stopped,
/// whatever the registration order is. It can therefore send the exceptions that the hosted services track
/// while they start and stop.
/// </para>
/// </remarks>
internal sealed partial class ApplicationInsightsTelemetryClient : ITelemetryClient, IHostedLifecycleService, IDisposable
{
    // The time limit for the flush when the host has stopped and when the process is about to end. It's the
    // client's own limit, because the hosted services share the host shutdown timeout, and the client is the
    // last to use it.
    private static readonly TimeSpan s_flushTimeout = TimeSpan.FromSeconds(3);

    private readonly TelemetryOptions _options;
    private readonly TelemetryCommonProperties _properties;
    private readonly ApplicationPolicies _policies;
    private readonly IUserSettingsStore _settings;
    private readonly ILogger<ApplicationInsightsTelemetryClient> _logger;
    private readonly Func<ITelemetryPipeline> _createPipeline;

    // Created for the first exception. A run that tracks no exception never gets the host name and the user
    // profile path, and never builds the regular expressions for them.
    private readonly Lazy<ExceptionDetailsProvider> _exceptionDetails;

    private readonly Lock _lock = new();
    private bool? _isEnabled;
    private bool _isStopped;
    private bool _isStorageDeletionPending;
    private ITelemetryPipeline? _pipeline;

    public ApplicationInsightsTelemetryClient(
        IOptions<TelemetryOptions> options,
        TelemetryCommonProperties properties,
        ApplicationPolicies policies,
        IUserSettingsStore settings,
        ILogger<ApplicationInsightsTelemetryClient> logger)
        : this(
            options,
            properties,
            policies,
            settings,
            logger,
            () => TelemetryPipeline.Create(options.Value.ConnectionString!, options.Value.StorageDirectory),
            PersonalDataRedactor.Create)
    {
    }

    // This constructor is for tests. createPipeline is called each time telemetry is enabled, and only if
    // there's a connection string. createRedactor is called once, for the first exception.
    internal ApplicationInsightsTelemetryClient(
        IOptions<TelemetryOptions> options,
        TelemetryCommonProperties properties,
        ApplicationPolicies policies,
        IUserSettingsStore settings,
        ILogger<ApplicationInsightsTelemetryClient> logger,
        Func<ITelemetryPipeline> createPipeline,
        Func<PersonalDataRedactor> createRedactor)
    {
        _options = options.Value;
        _properties = properties;
        _policies = policies;
        _settings = settings;
        _logger = logger;
        _createPipeline = createPipeline;
        _exceptionDetails = new Lazy<ExceptionDetailsProvider>(() => new ExceptionDetailsProvider(createRedactor()));
    }

    public Task StartingAsync(CancellationToken cancellationToken)
    {
        if (_options.ConnectionString is null)
        {
            Log.NoConnectionString(_logger);
            return Task.CompletedTask;
        }

        _settings.Changed += OnSettingsChanged;
        ApplySettings();

        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public void TrackException(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        Track(exception, isUnhandled: false);
    }

    public void TrackUnhandledException(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        Track(exception, isUnhandled: true);
    }

    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public async Task StoppedAsync(CancellationToken cancellationToken)
    {
        // Without this flush, the items that the channel still holds would be lost. On .NET, the channel
        // stores nothing when it's disposed or when the process exits. The shutdown token isn't passed on. It
        // is canceled when the host shutdown timeout elapses, which the other hosted services may have used
        // up, and the flush would then be skipped.
        if (Stop() is { } pipeline
            && !await pipeline.FlushAsync(s_flushTimeout, CancellationToken.None).ConfigureAwait(false))
        {
            Log.FlushFailed(_logger);
        }
    }

    public void Dispose()
    {
        // A host that fails to start is disposed without being stopped, so flush here too. Flush on a
        // thread-pool thread, because the calling thread can be the UI thread, and the awaits in the flush
        // must not resume on it.
        Task.Run(() => StoppedAsync(CancellationToken.None)).GetAwaiter().GetResult();

        lock (_lock)
        {
            _pipeline?.Dispose();
            _pipeline = null;
        }
    }

    private void Track(Exception exception, bool isUnhandled)
    {
        try
        {
            if (Volatile.Read(ref _pipeline) is null)
            {
                return;
            }

            // Get the details outside the lock. Reading the debug symbols and redacting the text take time,
            // and inside the lock they would delay a settings change and the host shutdown.
            var details = _exceptionDetails.Value.GetDetails(exception);
            var traceId = Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity
                ? activity.TraceId.ToHexString()
                : null;

            // This custom property tells an exception that ended the process from the others.
            var properties = isUnhandled
                ? _properties with
                {
                    Properties = new Dictionary<string, string>(_properties.Properties) { ["ExceptionKind"] = "Unhandled" },
                }
                : _properties;
            ITelemetryPipeline? pipeline;
            lock (_lock)
            {
                pipeline = _pipeline;
                pipeline?.TrackException(details, properties, traceId);
            }

            // The process is ending, so nothing else would send the item. Flush on a thread-pool thread,
            // because the calling thread can be the UI thread, and the awaits in the flush must not resume on
            // it. The wait has the same limit as the flush, because a busy thread pool can start the flush late,
            // and the flush can block on a lock that the crashing thread still holds.
            if (isUnhandled && pipeline is not null)
            {
                var flush = Task.Run(() => pipeline.FlushAsync(s_flushTimeout, CancellationToken.None));
                if (!flush.Wait(s_flushTimeout) || !flush.GetAwaiter().GetResult())
                {
                    Log.FlushFailed(_logger);
                }
            }
        }
        catch (Exception failure)
        {
            try
            {
                Log.TrackExceptionFailed(_logger, failure);
            }
            catch (Exception)
            {
                // A logger provider can throw to the code that logs. Tracking an exception must never cause
                // another one, and there's nowhere left to report this failure.
            }
        }
    }

    // Returns the pipeline to flush, on the first call only.
    private ITelemetryPipeline? Stop()
    {
        _settings.Changed -= OnSettingsChanged;

        lock (_lock)
        {
            if (_isStopped)
            {
                return null;
            }

            // A Changed handler can still be running on another thread. From now on, it must not dispose the
            // pipeline, which is about to be flushed. The next run applies the setting.
            _isStopped = true;

            return _pipeline;
        }
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        // The settings store raises Changed before SaveAsync completes, so a change to the telemetry setting
        // takes effect before the request that saves it gets its response.
        ApplySettings();
    }

    private void ApplySettings()
    {
        lock (_lock)
        {
            // Read the settings inside the lock. The settings store can raise Changed for two saves on two
            // threads in any order, and a value that was read before the lock was taken could be applied
            // after a newer one. The policy takes precedence over the user setting.
            var isPolicy = _policies.TelemetryEnabled is not null;
            var isEnabled = _policies.TelemetryEnabled ?? _settings.Current.TelemetryEnabled;
            if (_isStopped || isEnabled == _isEnabled)
            {
                return;
            }

            _isEnabled = isEnabled;
            if (isEnabled)
            {
                Enable(isPolicy);
            }
            else
            {
                Disable(isPolicy);
            }
        }
    }

    private void Enable(bool isPolicy)
    {
        // Telemetry is optional, so no failure to start it may stop the host from starting or make saving
        // the settings fail.
        try
        {
            // The items that couldn't be deleted when telemetry was disabled must not be sent now.
            if (_isStorageDeletionPending)
            {
                TelemetryPipeline.DeleteStorage(_options.StorageDirectory);
                _isStorageDeletionPending = false;
            }

            // A new pipeline also sends the items that an earlier run left in the storage directory.
            _pipeline = _createPipeline();
            Log.Enabled(_logger, isPolicy);
        }
        catch (Exception exception)
        {
            Log.EnableFailed(_logger, exception);
        }
    }

    private void Disable(bool isPolicy)
    {
        _pipeline?.Dispose();
        _pipeline = null;
        Log.Disabled(_logger, isPolicy);

        try
        {
            TelemetryPipeline.DeleteStorage(_options.StorageDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _isStorageDeletionPending = true;
            Log.StorageDirectoryNotDeleted(_logger, exception, _options.StorageDirectory);
        }
    }

    private static partial class Log
    {
        [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Telemetry is enabled. Set by policy: {IsPolicy}.")]
        public static partial void Enabled(ILogger logger, bool isPolicy);

        [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Telemetry is disabled. Set by policy: {IsPolicy}.")]
        public static partial void Disabled(ILogger logger, bool isPolicy);

        [LoggerMessage(
            EventId = 3,
            Level = LogLevel.Information,
            Message = "Telemetry is disabled because this build has no connection string.")]
        public static partial void NoConnectionString(ILogger logger);

        [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Failed to start telemetry. No telemetry is sent.")]
        public static partial void EnableFailed(ILogger logger, Exception exception);

        [LoggerMessage(
            EventId = 5,
            Level = LogLevel.Warning,
            Message = "Failed to delete the telemetry storage directory '{StorageDirectory}'. It will be deleted before telemetry is enabled again, or the next time the application starts with telemetry disabled.")]
        public static partial void StorageDirectoryNotDeleted(ILogger logger, Exception exception, string storageDirectory);

        [LoggerMessage(EventId = 6, Level = LogLevel.Warning, Message = "Failed to send an exception as telemetry.")]
        public static partial void TrackExceptionFailed(ILogger logger, Exception exception);

        [LoggerMessage(
            EventId = 8,
            Level = LogLevel.Warning,
            Message = "Failed to send or store the remaining telemetry before the application exited.")]
        public static partial void FlushFailed(ILogger logger);
    }
}
