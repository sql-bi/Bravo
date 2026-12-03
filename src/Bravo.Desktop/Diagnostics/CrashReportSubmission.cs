using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Network;
using Bravo.Desktop.Policies;
using Bravo.Desktop.Settings;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.Settings;
using Bravo.Platform.Windows.Updates;
using Microsoft.Extensions.Logging.Abstractions;
using ExceptionTelemetry = Microsoft.ApplicationInsights.DataContracts.ExceptionTelemetry;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Sends the crash of a crash report as telemetry: one exception item, rebuilt from the report and attributed to
/// the telemetry session of the run that crashed.
/// </summary>
/// <remarks>
/// The crash is sent automatically if a policy or the user setting enables telemetry, only when the user clicks
/// Send if the user setting disables it, and never if a policy disables it. The class reads the policies and the
/// user settings and never writes them.
/// </remarks>
internal sealed class CrashReportSubmission
{
    /// <summary>
    /// The name of the telemetry property that distinguishes a crash from the other exceptions that the host
    /// sends.
    /// </summary>
    internal const string KindPropertyName = "ExceptionKind";

    internal const string UnhandledKind = "Unhandled";

    /// <summary>
    /// The time that a send waits for the telemetry SDK to transmit the item or to save it in the telemetry store.
    /// </summary>
    private static readonly TimeSpan s_sendTimeout = TimeSpan.FromSeconds(5);

    private readonly Destination? _destination;
    private readonly Lock _gate = new();
    private Task<TelemetryDelivery>? _sending;

    private CrashReportSubmission(CrashReportSubmissionMode mode, Destination? destination = null)
    {
        Mode = mode;
        _destination = destination;
    }

    public CrashReportSubmissionMode Mode { get; }

    /// <summary>
    /// Decides whether and how the crash reporter sends the crash of <paramref name="report"/>, from the build,
    /// the policies and the user settings that applied to the process that crashed.
    /// </summary>
    public static CrashReportSubmission For(CrashReport report, CrashReporterStart start, BuildIdentity identity)
    {
        // ApplyToProcess sets the default proxy of the whole process, and stops the whole process from sending
        // the trace of an Activity, so it is passed only here, for the reporter process. A test passes its own
        // prepareNetwork to the overload below.
        return For(
            report,
            start,
            identity,
            static (settings, credentials) => ProxySelection.For(settings).ApplyToProcess(credentials));
    }

    /// <summary>
    /// <paramref name="prepareNetwork"/> applies the proxy of the user settings, with its credentials, to the
    /// process before the crash is sent.
    /// </summary>
    internal static CrashReportSubmission For(
        CrashReport report,
        CrashReporterStart start,
        BuildIdentity identity,
        Action<ProxySettings, ICredentials> prepareNetwork)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(identity);

        var dataFolder = DataFolder.For(identity, start.Development);
        var options = TelemetryOptions.For(identity, dataFolder, start.Development.TelemetryEndpoint);
        if (options.ConnectionString is not { } connectionString)
        {
            return new CrashReportSubmission(CrashReportSubmissionMode.NoTelemetry);
        }

        if (report.Session is not { } session || report.Exception.Chain is not { } chain)
        {
            return new CrashReportSubmission(CrashReportSubmissionMode.EarlierFormat);
        }

        ApplicationPolicies policies;
        try
        {
            policies = RegistryPolicyReader.Read(PolicyKeys.For(identity, start.Development));
        }
        catch (PolicyReadException)
        {
            return new CrashReportSubmission(CrashReportSubmissionMode.PoliciesUnreadable);
        }

        if (policies.TelemetryEnabled == false)
        {
            return new CrashReportSubmission(CrashReportSubmissionMode.Forbidden);
        }

        // Read the user settings as the host does: without a settings file, the telemetry setting is the choice
        // that the installer recorded. If the file cannot be read, the choice of the user is unknown: the crash is
        // then sent only on request, and the file is left unchanged.
        var installation = new RegistryInstallationReader(AppContext.BaseDirectory);
        var settings = new FileUserSettingsStore(
            SettingsServiceCollectionExtensions.GetFilePath(dataFolder),
            installation,
            new FileReplacer(TimeProvider.System),
            NullLogger<FileUserSettingsStore>.Instance);
        var consent = TelemetryConsent.Of(policies, settings.Current);
        var isOn = consent.IsGiven && !(consent.Source == TelemetryConsentSource.Option && settings.ReadFailed);
        var credentials = new ProxyCredentials(
            settings,
            new WindowsProxyCredentialStore(
                NetworkServiceCollectionExtensions.GetCredentialTargetName(identity),
                NullLogger<WindowsProxyCredentialStore>.Instance));

        var destination = new Destination(
            connectionString,
            options.StorageFolder,
            () => CreateItem(report, chain, TelemetryContext.Create(
                identity, new TelemetrySession(session), installation.Read(), WebViewRuntime.GetVersion())),
            () => prepareNetwork(settings.Current.Proxy, credentials));

        return new CrashReportSubmission(
            isOn ? CrashReportSubmissionMode.Automatic : CrashReportSubmissionMode.OnRequest,
            destination);
    }

    /// <summary>
    /// Builds the telemetry item from the exception chain of the report, with the time and the trace ID of the
    /// crash.
    /// </summary>
    private static ExceptionTelemetry CreateItem(
        CrashReport report,
        IReadOnlyList<ExceptionLink> chain,
        TelemetryContext context)
    {
        var item = ExceptionTelemetryFactory.Create(chain, context, report.Trace);
        item.Timestamp = report.Time;
        item.Properties[KindPropertyName] = UnhandledKind;

        return item;
    }

    /// <summary>
    /// Sends the crash once, on a thread pool thread, and waits at most 5 seconds for it to be transmitted.
    /// </summary>
    /// <remarks>
    /// A later call returns the task of the first send, whatever its outcome: a second send would also find the
    /// item that the first one left in the telemetry store, and the crash would be sent twice. The returned task
    /// never faults.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="Mode"/> is a mode that sends nothing.</exception>
    public Task<TelemetryDelivery> SendAsync()
    {
        if (_destination is not { } destination)
        {
            throw new InvalidOperationException($"A report in the mode {Mode} is not sent.");
        }

        lock (_gate)
        {
            var onRequest = Mode == CrashReportSubmissionMode.OnRequest;

            return _sending ??= Task.Run(() => SendNowAsync(destination, onRequest));
        }
    }

    /// <summary>
    /// Blocks until a send in progress completes, for at most <paramref name="timeout"/>.
    /// </summary>
    /// <remarks>
    /// Returns at once if no send was started.
    /// </remarks>
    public void WaitForSending(TimeSpan timeout)
    {
        Task? sending;
        lock (_gate)
        {
            sending = _sending;
        }

        sending?.Wait(timeout);
    }

    private static async Task<TelemetryDelivery> SendNowAsync(Destination destination, bool onRequest)
    {
        try
        {
            // Apply the proxy before sending: the Application Insights SDK takes the default proxy of the process
            // when it sends its first request.
            destination.PrepareNetwork();
            using var pipeline = TelemetryPipeline.Create(destination.ConnectionString, destination.StorageFolder);
            var delivery = await pipeline.SendAsync(destination.CreateItem(), s_sendTimeout).ConfigureAwait(false);

            // The Send button exists only while telemetry is disabled, and the next start of the application with
            // telemetry disabled deletes the telemetry store. An item that was left in the store would therefore
            // never be sent: report it as not sent.
            return onRequest && delivery == TelemetryDelivery.Kept ? TelemetryDelivery.NotSent : delivery;
        }
        catch (Exception)
        {
            // Whatever fails, from applying the proxy to writing the telemetry store, the dialog reports that the
            // crash was not sent.
            return TelemetryDelivery.NotSent;
        }
    }

    /// <summary>
    /// What a send needs.
    /// </summary>
    /// <remarks>
    /// <paramref name="StorageFolder"/> is the telemetry store, the folder where the items that could not be
    /// transmitted wait.
    /// </remarks>
    private sealed record Destination(
        string ConnectionString,
        string StorageFolder,
        Func<ExceptionTelemetry> CreateItem,
        Action PrepareNetwork);
}
