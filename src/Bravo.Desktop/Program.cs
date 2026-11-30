using System;
using System.Diagnostics;
using Bravo.Core.Policies;
using Bravo.Desktop.Activation;
using Bravo.Desktop.Diagnostics;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Policies;
using Bravo.Desktop.SingleInstance;
using Bravo.Desktop.Telemetry;
using Bravo.Platform.Windows.Browser;
using Bravo.Platform.Windows.Policies;
using Bravo.Platform.Windows.SingleInstance;

namespace Bravo.Desktop;

internal static partial class Program
{
    // Main is synchronous on purpose. [STAThread] has no effect on an async Main, and the code after an await
    // continues on another thread. Windows Forms needs the STA thread for the main window and its message loop,
    // and InstanceOwnership must be disposed on the thread that acquired it.
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        // Install the handler of unhandled exceptions as soon as Windows Forms is configured. Until WriteReportsIn
        // is called below, a crash writes no report and only shows a message box in this process. That includes
        // a crash of the crash reporter, which returns before that call.
        var crashReporting = new CrashReporting(
            TimeProvider.System,
            new CrashReporterProcess(),
            FatalExceptionDialog.Show,
            PersonalNames.OfCurrentUser);
        LastChanceExceptionHandling.Install(crashReporting);

        // Read once and passed on. The identity selects the single-instance names and the data folder below, so
        // that a development build runs next to the installed application.
        var identity = BuildIdentity.FromAssembly(typeof(Program).Assembly);

        // A process that crashed started this one to show its crash report: run the crash reporter and nothing
        // else of the application.
        if (CrashReporter.IsRequested(args, identity, out var reporterStart))
        {
            return CrashReporter.Run(reporterStart, identity, new DefaultBrowserLauncher());
        }

        var start = ActivationCommandLine.Parse(args, identity);
        var dataFolder = DataFolder.For(identity, start.Development);

        // The telemetry session of this run. The telemetry of the host, the telemetry of the web UI and the crash
        // report all carry its ID.
        var session = TelemetrySession.Start();
        crashReporting.WriteReportsIn(dataFolder, identity.Version, session, start.Development);

        // The single-instance arbitration comes before any code that opens the log, reads the policies or the user
        // settings, or creates the WebView2 profile. A second process returns here, so only the owner of the
        // instance reads and writes the data of the application. Add a startup step that does I/O after this
        // block, not before it. The one exception is a crash before this point, which writes its crash report.
        var names = InstanceNames.ForCurrentUserSession(identity.ApplicationId);
        var options = new SingleInstanceOptions();
        var arbiter = new SingleInstanceArbiter(names, options, TimeProvider.System);
        var arbitration = arbiter.Arbitrate(ActivationPayload.Encode(start.Request));
        if (!arbitration.IsOwner)
        {
            return SecondInstance.End(arbitration);
        }

        // Disposed last, after the host and the log: no other process becomes the owner while this one is still
        // stopping its services or writing its log.
        using (arbitration.Ownership)
        {
            // All the log records of the startup get the trace ID of this Activity, including the warning for a
            // log file that cannot be created. It is stopped before the host starts: an Activity that stays
            // current would give its trace ID to the requests and the services of the host.
            using var startActivity = new Activity("Bravo.Start").Start();

            // Declared before the host, so it is disposed after the host: the records that the host writes while
            // it stops are still logged.
            using var log = HostLog.Open(dataFolder, writeToEventLog: !identity.IsDevelopmentBuild, TimeProvider.System);
            using var crashLog = crashReporting.AttachLog(log);
            using var unobservedTaskExceptionLog = UnobservedTaskExceptionLog.Attach(log.Factory);
            var logger = log.Factory.CreateLogger(typeof(Program).FullName!);
            LogStarted(logger, identity, log.FilePath);

            // The policies are read once, here. A policy that changes while the application runs takes effect at
            // the next start.
            ApplicationPolicies policies;
            try
            {
                policies = RegistryPolicyReader.Read(PolicyKeys.For(identity, start.Development));
            }
            catch (PolicyReadException exception)
            {
                LogPoliciesUnreadable(logger, exception);

                // Release the single-instance ownership before showing the message box. A second process that
                // starts while the message box is open then becomes the owner, reads the policies itself and
                // shows the same message. Otherwise it would hand its activation over to this process, which has
                // no host to receive it.
                arbitration.Ownership.Dispose();
                var failureExitCode = PolicyReadFailureDialog.End(exception);
                LogEnded(logger, failureExitCode);

                return failureExitCode;
            }

            using var host = DesktopHost.Build(
                identity, dataFolder, start.Development, policies, arbitration.Ownership, options, log, session);
            startActivity.Stop();

            var exitCode = DesktopHost.Run(host, start.Request);
            LogEnded(logger, exitCode);

            return exitCode;
        }
    }
}
