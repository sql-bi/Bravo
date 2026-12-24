using System;
using System.Windows.Forms;
using Bravo.Dialogs;
using Bravo.Host;
using Bravo.Platform.Windows;
using Bravo.Shell;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Bravo;

internal sealed class BravoApplication : IDisposable
{
    private readonly WebApplication _host;

    private BravoApplication(WebApplication host)
    {
        _host = host;
    }

    public static BravoApplication Create(string[] args)
    {
        var builder = new BravoHostBuilder();
        // Never pass args to the host: with --urls, ASP.NET Core could expose the API to the network.
        builder.Services.AddSingleton(CommandLineArguments.Parse(args));
        builder.Services.AddDialogs();
        builder.Services.AddShell();
        builder.Services.AddWindowsPlatform();

        return new BravoApplication(builder.Build());
    }

    public void Dispose()
    {
        ((IDisposable)_host).Dispose();
    }

    public void Run()
    {
        // Start the host before creating any control. Creating the first control installs the Windows Forms
        // synchronization context, and blocking on the host after that could deadlock.
        _host.Start();
        Application.Run(_host.Services.GetRequiredService<MainForm>());

        // By now Application.Run has removed that synchronization context, so blocking here can't deadlock.
        _host.StopAsync().GetAwaiter().GetResult();
    }
}
