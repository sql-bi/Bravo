using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using Bravo.Api;
using Bravo.Api.Server;
using Bravo.Core.Activation;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Desktop.Activation;
using Bravo.Desktop.Development;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Network;
using Bravo.Desktop.Policies;
using Bravo.Desktop.Settings;
using Bravo.Desktop.Shell;
using Bravo.Desktop.SingleInstance;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.Updates;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.SingleInstance;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Hosting;

/// <summary>
/// The host of the application: the one place where its services are put together.
/// </summary>
internal static class DesktopHost
{
    /// <param name="identity">The build that was started.</param>
    /// <param name="dataFolder">Where the host keeps the data of the user.</param>
    /// <param name="development">What the command line of a development build asked its host for.</param>
    /// <param name="policies">What an administrator set for the application, read at the start.</param>
    /// <param name="ownership">The ownership of the instance, which the caller releases after the host.</param>
    /// <param name="singleInstanceOptions">The limits that the arbitration of this process used.</param>
    /// <param name="log">The log of the process, which the caller closes after the host.</param>
    /// <param name="session">The telemetry session of this run.</param>
    public static WebApplication Build(
        BuildIdentity identity,
        DataFolder dataFolder,
        DevelopmentOptions development,
        ApplicationPolicies policies,
        InstanceOwnership ownership,
        SingleInstanceOptions singleInstanceOptions,
        HostLog log,
        TelemetrySession session)
    {
        // An empty builder: no configuration file, no environment variable, no logging provider and no
        // server arrives with it. The host has what is added here, wherever the process was started from.
        var options = new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory };
        var builder = WebApplication.CreateEmptyBuilder(options);
        builder.Services.AddHostLog(log);

        // Registered before every other hosted service, so that it stops last and can still send the exceptions
        // of the other services while they stop.
        builder.Services.AddTelemetry(identity, dataFolder, session, development.TelemetryEndpoint);

        // A service that cannot be created fails the start, not the first use.
        builder.Host.UseDefaultServiceProvider(provider =>
        {
            provider.ValidateOnBuild = true;
            provider.ValidateScopes = true;
        });

        builder.WebHost.UseLoopbackServer();

        builder.Services.AddDesktopLifetime();
        builder.Services.AddApplicationInfo(identity);
        builder.Services.AddInstallation();
        builder.Services.AddShell(identity);
        builder.Services.AddWebView(identity, dataFolder);
        builder.Services.AddDevelopmentOptions(development);
        builder.Services.AddPolicies(policies);
        builder.Services.AddActivation();
        builder.Services.AddSingleInstance(ownership, singleInstanceOptions);
        builder.Services.AddUserSettings(dataFolder);
        builder.Services.AddUpdates(identity, development.UpdateFeedAddress);
        builder.Services.AddNetwork(identity);
        builder.Services.AddApi();

        var app = builder.Build();
        app.UseApi();

        return app;
    }

    /// <summary>
    /// Starts the host, runs the main window until it is closed, and stops the host.
    /// </summary>
    /// <param name="host">The host, which the caller disposes.</param>
    /// <param name="firstRequest">What the start of this process asked for.</param>
    /// <returns>The exit code of the process.</returns>
    public static int Run(WebApplication host, ActivationRequest firstRequest)
    {
        // The first start is an activation like the others, and the first of the queue.
        _ = host.Services.GetRequiredService<IActivationChannel>().Post(firstRequest);

        // Before any request: a client that the host does not create takes the default proxy of the process at
        // its first one. Not in Build, which the tests call in a process that they share.
        var proxy = host.Services.GetRequiredService<ProxySelection>();
        proxy.ApplyToProcess(host.Services.GetRequiredService<ProxyCredentials>());

        Start(host);
        try
        {
            var window = host.Services.GetRequiredService<IMainWindow>();
            host.Services.GetRequiredService<MainWindowRunner>().Run(window);
        }
        finally
        {
            // On the thread pool: what the services await must not resume on this thread, which has no
            // message loop any longer.
            Task.Run(() => host.StopAsync()).GetAwaiter().GetResult();
        }

        ThrowIfAServiceFailed(host.Services);

        return host.Services.GetRequiredService<ShellExit>().Code;
    }

    /// <summary>
    /// Starts the host. If a <see cref="BackgroundService"/> fails while the host starts, the host stops and
    /// cancels the start of the hosted services that have not started yet. This method then throws the exception of the failed
    /// service, not the <see cref="OperationCanceledException"/> of that cancellation.
    /// </summary>
    internal static void Start(WebApplication host)
    {
        try
        {
            host.Start();
        }
        catch (OperationCanceledException)
        {
            ThrowIfAServiceFailed(host.Services);
            throw;
        }
    }

    // On .NET 10, a host that stopped because a BackgroundService failed completes StopAsync without an exception,
    // and the process would exit as if nothing had failed. .NET 11 throws from StopAsync itself
    // (https://learn.microsoft.com/dotnet/core/compatibility/extensions/11/ihost-runasync-stopasync-throw-backgroundservice-failure):
    // remove the call after StopAsync in Run when the application moves to .NET 11. That breaking change does not
    // mention the start of the host: keep the call in Start until a test shows that .NET throws the exception of
    // the service there too.
    /// <summary>
    /// Throws the exception of a <see cref="BackgroundService"/> that failed or, if several failed, an
    /// <see cref="AggregateException"/> of their exceptions, as .NET 11 does. Does nothing if none failed. The
    /// host stopped when the first service failed, and the main window closed: the thrown exception is unhandled,
    /// so the process ends with a crash report.
    /// </summary>
    internal static void ThrowIfAServiceFailed(IServiceProvider services)
    {
        var failures = services.GetServices<IHostedService>()
            .OfType<BackgroundService>()
            .Select(service => service.ExecuteTask)
            .OfType<Task>()
            .Where(task => task.IsFaulted)
            .SelectMany(task => task.Exception!.InnerExceptions)
            .ToList();

        if (failures.Count == 1)
        {
            // Rethrow the exception of the service with its original stack trace, not the AggregateException of
            // its task.
            ExceptionDispatchInfo.Throw(failures[0]);
        }

        if (failures.Count > 1)
        {
            throw new AggregateException("Services of the background failed.", failures);
        }
    }
}
