using System;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Hosting;

namespace Bravo.Desktop;

internal static class Program
{
    // Main must stay synchronous. [STAThread] has no effect on an async Main, and Windows Forms requires an STA
    // thread for the main form and its message loop.
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var exceptionHandler = UnhandledExceptionHandler.Install();

        var options = BravoApplicationOptions.Parse(args);
        var environment = BravoApplication.CreateEnvironment(options);
        var session = TelemetrySession.Create();

        var builder = BravoApplication.CreateBuilder(options, environment, session);
        using var app = builder.Build();
        exceptionHandler.Attach(app.Services);

        return app.Run();
    }
}
