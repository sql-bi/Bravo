using System;
using System.Windows.Forms;
using Bravo.Core.Telemetry;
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

        // By default, Windows Forms catches an exception thrown on the UI thread and shows a dialog box that lets
        // the user continue. Rethrow it instead, so that the process terminates as it does for any other unhandled
        // exception. The mode must be set before the first window is created.
        // https://learn.microsoft.com/dotnet/api/system.windows.forms.application.setunhandledexceptionmode
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException, threadScope: false);

        var options = BravoApplicationOptions.Parse(args);
        var environment = BravoApplication.CreateEnvironment(options);
        var session = TelemetrySession.Create();

        var builder = BravoApplication.CreateBuilder(options, environment, session);
        using var app = builder.Build();

        return app.Run();
    }
}
