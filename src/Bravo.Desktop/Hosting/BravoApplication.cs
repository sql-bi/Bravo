using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Api.Events;
using Bravo.Core.Activation;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.Tabular;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Logging;
using Bravo.Platform.Windows.Activation;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Hosting;

/// <summary>
/// The Bravo application. It hosts the API server and the application's services, and runs the main form.
/// </summary>
internal sealed partial class BravoApplication : IHost, IAsyncDisposable
{
    /// <summary>
    /// The assembly metadata key for the semantic version of the build, such as <c>1.1.0</c> or
    /// <c>1.1.0-beta.1</c>.
    /// </summary>
    internal const string VersionMetadataName = "BravoVersion";

    /// <summary>
    /// The assembly metadata key that marks a self-contained build. The project sets it to <c>true</c>
    /// when the <c>SelfContained</c> property is <c>true</c>.
    /// </summary>
    internal const string SelfContainedMetadataName = "BravoSelfContained";

    /// <summary>
    /// The name of the activity that gives the startup log records their trace ID.
    /// </summary>
    internal const string StartupActivityName = "Bravo.Startup";

    private const string UnknownVersion = "0.0.0";

    private readonly WebApplication _app;
    private readonly ILogger<BravoApplication> _logger;
    private readonly ActivityContext _startupTrace;

    internal BravoApplication(WebApplication app, ActivityContext startupTrace)
    {
        _app = app;
        _logger = app.Services.GetRequiredService<ILogger<BravoApplication>>();
        _startupTrace = startupTrace;

        // The file logger provider can't log its own failure, so log it here.
        var fileLogger = app.Services.GetRequiredService<FileLoggerProvider>();
        fileLogger.WriteFailed += exception => Log.LogFileWriteFailed(_logger, exception);
    }

    public IServiceProvider Services => _app.Services;

    /// <summary>
    /// Creates the environment for the current process from the specified options and the assembly metadata
    /// written at build time. This method performs no file I/O.
    /// </summary>
    public static BravoHostEnvironment CreateEnvironment(BravoApplicationOptions options)
    {
        return CreateEnvironment(options, typeof(BravoApplication).Assembly);
    }

    /// <summary>
    /// Creates a builder with all module services already registered. The instance is the current instance,
    /// which has registered the key that <see cref="GetAppInstanceKey"/> returns.
    /// </summary>
    public static BravoApplicationBuilder CreateBuilder(
        BravoApplicationOptions options,
        BravoHostEnvironment environment,
        AppInstance instance,
        TelemetrySession session)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(session);

        return new BravoApplicationBuilder(options, environment, instance, session);
    }

    /// <summary>
    /// Returns the key that the application registers with <see cref="AppInstance.FindOrRegisterForKey"/>, so
    /// that one instance runs for each data directory.
    /// </summary>
    public static string GetAppInstanceKey(BravoHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        // Instances that use different data directories share no data, so they can run side by side, as the
        // process tests do next to a developer's own build. The hash keeps the key short, and the directory is
        // compared without regard to case, as Windows compares paths.
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(environment.AppDataDirectory));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()));

        return $"{environment.ApplicationId}.{Convert.ToHexString(hash, 0, 8)}";
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        return _app.StartAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        return _app.StopAsync(cancellationToken);
    }

    /// <summary>
    /// Starts the host, runs the main form's message loop on the calling thread, and stops the host after
    /// the form closes.
    /// </summary>
    /// <remarks>
    /// This method must be called on the STA thread. Before it starts the host, it reads the administrator
    /// policies and the user settings, and it applies the proxy that the settings specify to the process. If a
    /// policy registry key can't be read, it shows a message and returns
    /// <see cref="ExitCode.PoliciesUnreadable"/> without starting the host.
    /// </remarks>
    /// <returns>
    /// The process exit code, which is the one that the main form's message loop returns unless the policies
    /// can't be read.
    /// </returns>
    public int Run()
    {
        var options = Services.GetRequiredService<BravoApplicationOptions>();

        // Continue the trace that the builder started, so that every startup log record has the same trace ID.
        // Stop the activity before the host starts, because requests and hosted services would otherwise
        // inherit its trace ID.
        var activity = new Activity(StartupActivityName)
            .SetParentId(_startupTrace.TraceId, _startupTrace.SpanId, _startupTrace.TraceFlags);
        using (activity.Start())
        {
            LogStartup();

            try
            {
                // Resolving the policies for the first time reads them from the registry.
                _ = Services.GetRequiredService<ApplicationPolicies>();
            }
            catch (PolicyReadException exception)
            {
                Log.PoliciesUnreadable(_logger, exception, exception.KeyName);

                // Unregister the key before the message is shown. A process that starts while the message is
                // open then reads the policies and shows the message itself, instead of redirecting its
                // activation to an instance that has no main form.
                Services.GetRequiredService<AppInstance>().UnregisterKey();
                ShowPoliciesUnreadableMessage(exception.KeyName);
                Log.Ended(_logger, ExitCode.PoliciesUnreadable);

                return ExitCode.PoliciesUnreadable;
            }

            // The settings store reads the settings file when it's created.
            var settings = Services.GetRequiredService<FileUserSettingsStore>();

            // Apply the proxy from the settings to the process before the host starts. An HTTP client that a
            // library creates has none of the application's handlers, and it keeps the process defaults that
            // it finds when it's created and when it sends its first request.
            var proxy = Services.GetRequiredService<ApplicationProxy>();
            proxy.ApplyToProcess(Services.GetRequiredService<ProxyCredentials>());

            // Publish the activation before the host starts so that it's the first event the web UI reads. The web UI
            // answers it with a request for the model of the activation's server, so record the server first.
            Services.GetRequiredService<ActivatedServers>().Add(options.ActivationArguments);
            var events = Services.GetRequiredService<IHostEventPublisher>();
            events.PublishActivation(options.ActivationArguments);
            if (settings.ReadFailed)
            {
                events.PublishSettingsReadFailed();
            }
        }

        Start();
        int exitCode;
        try
        {
            exitCode = RunMainForm();
        }
        catch (Exception exception)
        {
            // Stop the host, and then let the exception from the message loop propagate. If the host fails to
            // stop as well, throw both exceptions so that neither one is lost.
            try
            {
                Stop();
            }
            catch (Exception stopException)
            {
                throw new AggregateException(exception, stopException);
            }

            throw;
        }

        Stop();
        ThrowIfBackgroundServiceFailed(Services);
        Log.Ended(_logger, exitCode);

        return exitCode;
    }

    public void Dispose()
    {
        ((IDisposable)_app).Dispose();
    }

    public ValueTask DisposeAsync()
    {
        return _app.DisposeAsync();
    }

    internal static BravoHostEnvironment CreateEnvironment(BravoApplicationOptions options, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(assembly);

        var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToList();
        var fileVersion = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
        var environmentName = options.EnvironmentName;
        var isDevelopment = string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);

        return new BravoHostEnvironment
        {
            EnvironmentName = environmentName,
            ApplicationVersion = GetApplicationVersion(assembly),
            FileVersion = Version.TryParse(fileVersion, out var parsed) ? parsed : new Version(0, 0, 0, 0),
            IsSelfContained = metadata.Exists(entry => entry.Key == SelfContainedMetadataName
                && string.Equals(entry.Value, bool.TrueString, StringComparison.OrdinalIgnoreCase)),
            ContentRootPath = AppContext.BaseDirectory,
            AppDataDirectory = options.AppDataDirectory ?? GetDefaultAppDataDirectory(isDevelopment),
        };
    }

    /// <summary>
    /// Returns the semantic version of the build that the specified assembly belongs to.
    /// </summary>
    internal static string GetApplicationVersion(Assembly assembly)
    {
        var version = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(entry => entry.Key == VersionMetadataName)?.Value;

        // Every build of the project sets the version. Only an assembly from another source, such as a test,
        // lacks it.
        return string.IsNullOrWhiteSpace(version) ? UnknownVersion : version;
    }

    /// <summary>
    /// Throws the exception that caused a <see cref="BackgroundService"/> to fail. If more than one service
    /// failed, throws an <see cref="AggregateException"/> that contains all the exceptions.
    /// </summary>
    /// <remarks>
    /// By the time this method is called, the failure has already stopped the host and closed the main form.
    /// The exception is left unhandled so that the process terminates as it does for any other unhandled
    /// exception.
    /// </remarks>
    internal static void ThrowIfBackgroundServiceFailed(IServiceProvider services)
    {
        // On .NET 10, StopAsync completes without an exception when the host stopped because a BackgroundService
        // failed. .NET 11 throws from StopAsync, which makes the call that follows StopAsync in Run redundant.
        // https://learn.microsoft.com/dotnet/core/compatibility/extensions/11/ihost-runasync-stopasync-throw-backgroundservice-failure
        var failures = services.GetServices<IHostedService>()
            .OfType<BackgroundService>()
            .Select(service => service.ExecuteTask)
            .OfType<Task>()
            .Where(task => task.IsFaulted)
            .SelectMany(task => task.Exception!.InnerExceptions)
            .ToList();

        if (failures.Count == 1)
        {
            // Rethrow the original exception with its stack trace instead of the task's AggregateException.
            ExceptionDispatchInfo.Throw(failures[0]);
        }

        if (failures.Count > 1)
        {
            throw new AggregateException("More than one background service failed.", failures);
        }
    }

    /// <summary>
    /// Returns the message that tells the user why the application can't start. The message names the registry
    /// key so that the administrator who helps the user knows where to look.
    /// </summary>
    internal static string GetPoliciesUnreadableMessage(string keyName)
    {
        return $"{BravoHostEnvironment.ProductName} can't start because it can't read the policies that your organization set for it."
            + Environment.NewLine
            + Environment.NewLine
            + $"Ask your administrator to check the permissions on the registry key {keyName}.";
    }

    private static void ShowPoliciesUnreadableMessage(string keyName)
    {
        _ = MessageBox.Show(
            GetPoliciesUnreadableMessage(keyName),
            BravoHostEnvironment.ProductName,
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }

    // A development build uses a separate data directory so that it can run side by side with the installed
    // application. The uninstall deletes the release build's directory by name (src/Bravo.Setup/AppDataDirectory.cs).
    private static string GetDefaultAppDataDirectory(bool isDevelopment)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        return Path.Combine(localAppData, isDevelopment ? "Bravo.Development" : "Bravo");
    }

    private void LogStartup()
    {
        var fileLogger = Services.GetRequiredService<FileLoggerProvider>();
        if (fileLogger.LogFileError is { } error)
        {
            Log.LogFileNotCreated(_logger, error);
        }

        Log.Started(_logger, Services.GetRequiredService<BravoHostEnvironment>(), fileLogger.LogFilePath);
    }

    private void Start()
    {
        try
        {
            _app.Start();
        }
        catch (OperationCanceledException)
        {
            // When a BackgroundService fails during startup, the host stops and cancels the hosted services that
            // haven't started yet. Report the service failure rather than the cancellation.
            ThrowIfBackgroundServiceFailed(Services);
            throw;
        }
    }

    private void Stop()
    {
        try
        {
            // Stop the host on a thread-pool thread. This thread no longer pumps messages and is blocked here, so
            // an await in a hosted service must not resume on it.
            Task.Run(() => _app.StopAsync()).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // A BackgroundService that failed is the reason the host is stopping. Report that failure rather than
            // the failure to stop.
            ThrowIfBackgroundServiceFailed(Services);
            throw;
        }
    }

    // Tie the main form's lifetime to the host. If the host stops first, close the form. If the form closes
    // first, Run stops the host.
    private int RunMainForm()
    {
        var lifetime = Services.GetRequiredService<IHostApplicationLifetime>();
        if (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            return ExitCode.Success;
        }

        var mainForm = Services.GetRequiredService<IMainForm>();
        var dispatcher = Services.GetRequiredService<MainFormDispatcher>();
        var instance = Services.GetRequiredService<AppInstance>();
        var events = Services.GetRequiredService<IHostEventPublisher>();
        var activatedServers = Services.GetRequiredService<ActivatedServers>();

        // Another start of the application redirects its activation to this instance. The web UI handles the
        // activation as it handles the activation of this start.
        void OnActivated(object? sender, AppActivationArguments arguments)
        {
            activatedServers.Add(arguments);
            events.PublishActivation(arguments);
            mainForm.BringToForeground();
        }

        using (lifetime.ApplicationStopping.Register(mainForm.RequestClose))
        {
            // Services reach the form through the dispatcher only while its message loop runs.
            dispatcher.Attach(mainForm);
            instance.Activated += OnActivated;
            try
            {
                return mainForm.RunMessageLoop();
            }
            finally
            {
                instance.Activated -= OnActivated;
                dispatcher.Detach();
            }
        }
    }

    private static partial class Log
    {
        public static void Started(ILogger logger, BravoHostEnvironment environment, string? logFilePath)
        {
            var isDevelopmentBuild = environment.IsDevelopment();
            Started(
                logger,
                environment.ApplicationVersion,
                isDevelopmentBuild,
                RuntimeInformation.FrameworkDescription,
                environment.IsSelfContained,
                RuntimeInformation.ProcessArchitecture,
                RuntimeInformation.OSDescription,
                logFilePath ?? "none");
        }

        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Information,
            Message = "Bravo {Version} started. Development build: {IsDevelopmentBuild}. Runtime: {Runtime}. Self-contained: {IsSelfContained}. Process architecture: {Architecture}. OS: {OperatingSystem}. Log file: {LogFile}.")]
        private static partial void Started(
            ILogger logger,
            string version,
            bool isDevelopmentBuild,
            string runtime,
            bool isSelfContained,
            Architecture architecture,
            string operatingSystem,
            string logFile);

        [LoggerMessage(
            EventId = 2,
            Level = LogLevel.Error,
            Message = "Failed to read the policies from the registry key '{KeyName}'. Bravo doesn't run without its policies.")]
        public static partial void PoliciesUnreadable(ILogger logger, Exception exception, string keyName);

        [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Bravo exited with exit code {ExitCode}.")]
        public static partial void Ended(ILogger logger, int exitCode);

        [LoggerMessage(
            EventId = 4,
            Level = LogLevel.Warning,
            Message = "Failed to create the log file. Logging to a file is disabled for this run.")]
        public static partial void LogFileNotCreated(ILogger logger, Exception exception);

        [LoggerMessage(
            EventId = 5,
            Level = LogLevel.Warning,
            Message = "Failed to write to the log file. Logging to a file is disabled for the rest of this run.")]
        public static partial void LogFileWriteFailed(ILogger logger, Exception exception);
    }
}
