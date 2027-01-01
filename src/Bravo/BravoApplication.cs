using System;
using System.Windows.Forms;
using Bravo.Core.AnalysisServices.Servers;
using Bravo.Core.Files;
using Bravo.Core.Links;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Startup;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.Platform.Windows;
using Bravo.Platform.Windows.PowerBI.Desktop;
using Bravo.Platform.Windows.SingleInstance;
using Bravo.Shell;
using Dax.Formatter;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bravo;

internal sealed class BravoApplication : IDisposable
{
    // A Bravo that starts while another one is closing waits for it, so the second limit must be longer than the first.
    private static readonly TimeSpan s_shutdownTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_startTimeout = TimeSpan.FromSeconds(10);

    private readonly CommandLineArguments _arguments;
    private readonly BravoInstance _instance;

    private BravoApplication(CommandLineArguments arguments, BravoInstance instance)
    {
        _arguments = arguments;
        _instance = instance;
    }

    public static BravoApplication Create(string[] args)
    {
        var arguments = CommandLineArguments.Parse(args);
        var instance = new BravoInstance(new TaskDialogService());

        return new BravoApplication(arguments, instance);
    }

    public void Dispose()
    {
        // From here on, another Bravo can start, so nothing may still be writing the user's data.
        _instance.Dispose();
    }

    public void Run()
    {
        // Do this first. If another Bravo is open, this one must not touch the user's data.
        if (!_instance.TryStart(_arguments, s_startTimeout))
        {
            return;
        }

        using var host = BuildHost();

        // Start the host before creating any control. Creating the first control installs the Windows Forms
        // synchronization context, and blocking on the host after that could deadlock.
        host.Start();
        Application.Run(host.Services.GetRequiredService<MainFormContext>());

        // By now Application.Run has removed that synchronization context, so blocking here can't deadlock.
        host.StopAsync().GetAwaiter().GetResult();
    }

    private IHost BuildHost()
    {
        var builder = new BravoHostBuilder();
        builder.Services.AddDialogs();
        builder.Services.AddShell();
        builder.Services.AddSingleton<ApplicationInstance>(_instance);
        builder.Services.AddSingleton<IAnalysisServicesEngineClient, AnalysisServicesEngineClient>();
        builder.Services.AddSingleton<IBrowserLauncher, BrowserLauncher>();
        builder.Services.AddSingleton<IDaxFormatterClient, DaxFormatterClient>();
        builder.Services.AddSingleton<IFileLauncher, FileLauncher>();
        builder.Services.AddSingleton<IServiceAuthenticator, ServiceAuthenticator>();
        builder.Services.AddSingleton<IServiceEngineClient, ServiceEngineClient>();
        builder.Services.AddWindowsPlatform();
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = s_shutdownTimeout);

        var host = builder.Build();
        var reportName = DesktopExternalTool.GetReportName(Environment.ProcessId);
        host.Services.GetRequiredService<StartupQueue>().Enqueue(new StartupRequest(_arguments, reportName));

        return host;
    }
}
