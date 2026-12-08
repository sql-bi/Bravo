using System;
using System.Diagnostics;
using System.IO;
using Bravo.Api;
using Bravo.Api.Server;
using Bravo.Core.Hosting;
using Bravo.Core.Telemetry;
using Bravo.Core.Updates;
using Bravo.Desktop.Development;
using Bravo.Desktop.Logging;
using Bravo.Desktop.Network;
using Bravo.Desktop.Policies;
using Bravo.Desktop.PowerBIDesktop;
using Bravo.Desktop.PowerBIService;
using Bravo.Desktop.Settings;
using Bravo.Desktop.Tabular;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.Updates;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Activation;
using Bravo.Platform.Windows.Hosting;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Policies;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using Microsoft.Win32;

namespace Bravo.Desktop.Hosting;

/// <summary>
/// A builder for <see cref="BravoApplication"/>. The constructor registers the services for every module, which
/// makes it the application's only composition root.
/// </summary>
internal sealed class BravoApplicationBuilder
{
    // The name of the log directory, which is in the data directory.
    private const string LogDirectoryName = "Logs";

    // Windows gives an application the same amount of time to respond to WM_ENDSESSION.
    // https://learn.microsoft.com/windows/win32/shutdown/shutdown-changes-for-windows-vista
    private static readonly TimeSpan s_shutdownTimeout = TimeSpan.FromSeconds(5);

    private readonly WebApplicationBuilder _innerBuilder;

    internal BravoApplicationBuilder(
        BravoApplicationOptions options,
        BravoHostEnvironment environment,
        AppInstance instance,
        TelemetrySession session)
    {
        Environment = environment;

        // The empty builder adds no configuration sources, logging providers, or server, so neither
        // appsettings.json nor environment variables can change how the application behaves.
        _innerBuilder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ApplicationName = BravoHostEnvironment.ApplicationName,
            EnvironmentName = environment.EnvironmentName,
            ContentRootPath = environment.ContentRootPath,
        });

        // Validate the container at build time so that a missing dependency fails at startup, not on first use.
        _innerBuilder.Host.UseDefaultServiceProvider(provider =>
        {
            provider.ValidateOnBuild = true;
            provider.ValidateScopes = true;
        });
        _innerBuilder.WebHost.UseLoopbackServer();

        Services.AddSingleton(options);
        Services.AddSingleton(environment);

        // The container doesn't dispose an instance registered as an object. Main disposes it after the
        // application, on the thread that registered its key.
        Services.AddSingleton(instance);
        Services.AddSingleton(session);
        AddLogging();

        // The host uses the last registered IHostLifetime, so this registration replaces the console lifetime.
        Services.AddSingleton<IHostLifetime, NullLifetime>();
        Services.Configure<HostOptions>(host => host.ShutdownTimeout = s_shutdownTimeout);

        Services.AddSingleton<IInstallationReader, RegistryInstallationReader>();

        // The policies are read from the registry when they're first resolved, which Run does before the host
        // starts. Don't resolve them, or a service that depends on them, while the host is built.
        Services.AddPolicies();
        Services.AddUserSettings();
        Services.AddNetwork();
        Services.AddTelemetry();
        Services.AddUpdates();
        Services.AddPowerBIDesktop();
        Services.AddPowerBIService();
        Services.AddTabularConnections();

        Services.AddWebView();
        Services.AddMainForm();
        Services.AddApi();

        if (environment.IsDevelopment())
        {
            AddDevelopmentOptions(options);
        }
    }

    /// <summary>
    /// Gets information about the environment the application is running in.
    /// </summary>
    public BravoHostEnvironment Environment { get; }

    public IServiceCollection Services => _innerBuilder.Services;

    public ILoggingBuilder Logging => _innerBuilder.Logging;

    public BravoApplication Build()
    {
        // Start the startup trace here, so that the log records written while the host is built have the same
        // trace ID as the records that Run writes before the host starts.
        using var activity = new Activity(BravoApplication.StartupActivityName).Start();

        var app = _innerBuilder.Build();
        app.UseApi();

        return new BravoApplication(app, activity.Context);
    }

    private void AddLogging()
    {
        // AddApi sets the log levels, which apply to every provider.
        Logging.AddFile(file => file.LogDirectory = Path.Combine(Environment.AppDataDirectory, LogDirectoryName));

        // A development build doesn't write to the Windows Event Log, so running the application or its tests
        // leaves no entries on a developer machine.
        if (!Environment.IsDevelopment())
        {
            // With its default settings, the provider writes to the Application log under the ".NET Runtime"
            // event source. The application doesn't register its own event source, because that requires
            // administrator rights, which a per-user installation doesn't have.
            Logging.AddEventLog();

            // The Event Log isn't a tracing tool, so write only warnings and errors to it.
            // https://learn.microsoft.com/windows/win32/eventlog/logging-guidelines
            Logging.AddFilter<EventLogLoggerProvider>(category: null, LogLevel.Warning);

            // An Event Log entry has no field for a trace ID. With this option, the logger factory adds the
            // current trace ID to the scopes of each log record, and the provider writes the scopes to the entry
            // text.
            Logging.Configure(factory => factory.ActivityTrackingOptions = ActivityTrackingOptions.TraceId);
        }
    }

    private void AddDevelopmentOptions(BravoApplicationOptions options)
    {
        // A development build ignores the policies that are deployed to the computer and to the user. It reads
        // only the registry key that --dev-policy-key specifies.
        Services.Configure<RegistryPolicyReaderOptions>(reader =>
        {
            reader.Keys.Clear();
            if (options.PolicyKeyName is { } keyName)
            {
                reader.Keys.Add(new RegistryPolicyKey(Registry.CurrentUser, keyName));
            }
        });

        Services.Configure<WindowsProxyCredentialStoreOptions>(store =>
            store.TargetName = WindowsProxyCredentialStoreOptions.DevelopmentTargetName);

        // A development build never reads the update feed of the releases. It reads only the feed that
        // --dev-update-feed specifies, and without it, every update check fails.
        Services.Configure<UpdateCheckOptions>(updates => updates.FeedAddress = options.UpdateFeedAddress);

        // A development build has no built-in connection string. It sends telemetry only to the endpoint that
        // --dev-telemetry-endpoint specifies.
        if (options.TelemetryEndpoint is { } telemetryEndpoint)
        {
            Services.Configure<TelemetryOptions>(telemetry =>
                telemetry.ConnectionString = TelemetryOptions.CreateDevelopmentConnectionString(telemetryEndpoint));
        }

        // Only a development build has DevTools and the browser accelerator keys, such as F12 and F5, and can
        // use a WebView2 Runtime other than the installed one.
        Services.Configure<WebViewOptions>(webView =>
        {
            webView.AreDevToolsEnabled = true;
            webView.BrowserExecutableFolder = options.BrowserExecutableFolder;
        });

        if (options.AllowedOrigin is { } origin)
        {
            Services.Configure<ApiOptions>(api => api.AllowedOrigins.Add(origin));
        }

        if (options.ConnectionFilePath is not null)
        {
            Services.AddHostedService<ConnectionFileWriter>();
        }

        if (options.Crash is not null)
        {
            Services.AddHostedService<DevelopmentCrashTrigger>();
        }
    }
}
