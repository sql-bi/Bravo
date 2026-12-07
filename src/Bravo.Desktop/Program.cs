using System;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Hosting;
using Bravo.Platform.Windows.Activation;

namespace Bravo.Desktop;

internal static class Program
{
    // Main must stay synchronous. [STAThread] has no effect on an async Main, and Windows Forms requires an STA
    // thread for the main form and its message loop. The instance must also unregister its key on the thread
    // that registered it.
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var exceptionHandler = UnhandledExceptionHandler.Install();

        var options = BravoApplicationOptions.Parse(args);
        var environment = BravoApplication.CreateEnvironment(options);

        // Check for a running instance before anything reads or writes the data directory, so that only one
        // process uses it. Dispose the instance last, after the application has stopped and closed its log.
        using var instance = AppInstance.FindOrRegisterForKey(BravoApplication.GetAppInstanceKey(environment));
        if (!instance.IsCurrent)
        {
            var redirected = instance.RedirectActivationToAsync(options.ActivationArguments).GetAwaiter().GetResult();

            return redirected ? ExitCode.Success : ExitCode.ActivationNotDelivered;
        }

        var session = TelemetrySession.Create();
        var builder = BravoApplication.CreateBuilder(options, environment, instance, session);
        using var app = builder.Build();
        exceptionHandler.Attach(app.Services);

        return app.Run();
    }
}
