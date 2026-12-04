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
using Bravo.Desktop.PowerBI;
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
/// The composition root of the application: <see cref="Build"/> is the only code that creates the host, and
/// every service is registered from it.
/// </summary>
internal static class DesktopHost
{
    /// <summary>
    /// Builds the host from the objects that <c>Program.Main</c> created before it.
    /// </summary>
    /// <remarks>
    /// The host does not dispose <paramref name="ownership"/> or <paramref name="log"/>: the caller disposes both
    /// after the host.
    /// </remarks>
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
        // CreateEmptyBuilder adds no configuration source, no logging provider and no server. The host has only
        // what this method adds, so no appsettings.json file and no environment variable changes its behavior.
        var options = new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory };
        var builder = WebApplication.CreateEmptyBuilder(options);
        builder.Services.AddHostLog(log);

        // Registered before every other hosted service, so that it stops last and can still send the exceptions
        // of the other services while they stop.
        builder.Services.AddTelemetry(identity, dataFolder, session, development.TelemetryEndpoint);

        // Validate the container when the host is built: a service with a missing dependency then fails the start,
        // not the first request that needs it.
        builder.Host.UseDefaultServiceProvider(provider =>
        {
            provider.ValidateOnBuild = true;
            provider.ValidateScopes = true;
        });

        builder.WebHost.UseLoopbackServer();

        // Each component registers its services in its own extension method on IServiceCollection. A new
        // component adds its method, and its call here.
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
        builder.Services.AddPowerBIDesktop();
        builder.Services.AddPowerBIService(dataFolder);
        builder.Services.AddTabularSessions();
        builder.Services.AddApi();

        var app = builder.Build();
        app.UseApi();

        return app;
    }

    /// <summary>
    /// Starts the host, runs the message loop of the main window on the calling thread until the window closes,
    /// and stops the host.
    /// </summary>
    /// <remarks>
    /// Call it on the STA thread. The caller disposes <paramref name="host"/>.
    /// </remarks>
    /// <returns>The exit code of the process.</returns>
    public static int Run(WebApplication host, ActivationRequest firstRequest)
    {
        // The request of this process goes through the same channel as the requests of later processes. It is
        // posted before the host starts HandOverListener, so it is the first in the queue.
        _ = host.Services.GetRequiredService<IActivationChannel>().Post(firstRequest);

        // Before any HTTP client that the host does not create exists, such as the one of a library: it takes the
        // default proxy of the process at its first request, and whether it sends the trace of the host when it
        // is created. Not in Build, which the tests call in a process that they share.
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
            // StopAsync runs on the thread pool so that no await in a service resumes on this thread: its message
            // loop has ended, and this call blocks it.
            Task.Run(() => host.StopAsync()).GetAwaiter().GetResult();
        }

        ThrowIfAServiceFailed(host.Services);

        return host.Services.GetRequiredService<ShellExit>().Code;
    }

    /// <summary>
    /// Starts the host.
    /// </summary>
    /// <remarks>
    /// If a <see cref="BackgroundService"/> fails while the host starts, the host stops and cancels the start of
    /// the hosted services that have not started yet. This method then throws the exception of the failed service,
    /// not the <see cref="OperationCanceledException"/> of that cancellation.
    /// </remarks>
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

    /// <summary>
    /// Throws the exception of a <see cref="BackgroundService"/> that failed or, if several failed, an
    /// <see cref="AggregateException"/> of their exceptions, as .NET 11 does.
    /// </summary>
    /// <remarks>
    /// Does nothing if none failed. The host stopped when the first service failed, and the main window closed: the
    /// thrown exception is unhandled, so the process ends with a crash report.
    /// </remarks>
    internal static void ThrowIfAServiceFailed(IServiceProvider services)
    {
        // On .NET 10, a host that stopped because a BackgroundService failed completes StopAsync without an exception,
        // and the process would exit as if nothing had failed. .NET 11 throws from StopAsync itself
        // (https://learn.microsoft.com/dotnet/core/compatibility/extensions/11/ihost-runasync-stopasync-throw-backgroundservice-failure):
        // remove the call after StopAsync in Run when the application moves to .NET 11. That breaking change does not
        // mention the start of the host: keep the call in Start until a test shows that .NET throws the exception of
        // the service there too.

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
