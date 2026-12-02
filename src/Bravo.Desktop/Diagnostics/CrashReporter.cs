using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using Bravo.Core.Browser;
using Bravo.Desktop.Activation;
using Bravo.Desktop.Development;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The crash reporter mode of the application: a process started by a process of the application that crashed, to
/// show its crash report and to send the crash as telemetry.
/// </summary>
/// <remarks>
/// It skips the single-instance arbitration, opens no log and builds no host: it shows the report and exits.
/// </remarks>
internal static class CrashReporter
{
    /// <summary>
    /// The command-line switch that starts the crash reporter.
    /// </summary>
    /// <remarks>
    /// The path of the crash report file follows it.
    /// </remarks>
    public const string SwitchName = "--crash-report";

    /// <summary>
    /// The time that the reporter waits, after the user closed its dialog, for a send that is still in progress.
    /// </summary>
    private static readonly TimeSpan s_sendingWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="args"/> is a command line of the crash reporter:
    /// <see cref="SwitchName"/>, the path of the report and, in a development build only, the development options
    /// of the process that crashed.
    /// </summary>
    /// <remarks>
    /// <paramref name="start"/> then holds the path and those options.
    /// </remarks>
    public static bool IsRequested(
        string[] args,
        BuildIdentity identity,
        [NotNullWhen(true)] out CrashReporterStart? start)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(identity);

        start = null;
        if (args is not [SwitchName, var reportPath, .. var options])
        {
            return false;
        }

        // Nothing may follow the report path except --dev-name=value options, and those only in a development
        // build. Any other command line is not a start of the reporter: Power BI Desktop, for example, starts the
        // application as an external tool with arguments of its own.
        if (options.Length > 0 && (!identity.IsDevelopmentBuild || !options.All(IsDevelopmentOption)))
        {
            return false;
        }

        var development = options.Length == 0
            ? DevelopmentOptions.None
            : ActivationCommandLine.Parse(options, identity).Development;
        start = new CrashReporterStart(reportPath, development);
        return true;
    }

    /// <summary>
    /// Creates the command-line arguments that start the crash reporter for the report at
    /// <paramref name="reportPath"/>.
    /// </summary>
    /// <remarks>
    /// The development options that the reporter needs to send the crash are passed on, each only if it is set: the
    /// data folder, the policy key and the telemetry endpoint of the process that crashed.
    /// </remarks>
    public static List<string> CreateArguments(string reportPath, DevelopmentOptions development)
    {
        ArgumentNullException.ThrowIfNull(development);

        List<string> arguments = [SwitchName, reportPath];
        AddOption(arguments, ActivationCommandLine.DataFolderOptionName, development.DataFolderPath);
        AddOption(arguments, ActivationCommandLine.PolicyKeyOptionName, development.PolicyKeyName);
        AddOption(arguments, ActivationCommandLine.TelemetryEndpointOptionName, development.TelemetryEndpoint);
        return arguments;
    }

    /// <summary>
    /// Shows the crash report in a dialog until the user closes it, and sends the crash as telemetry if
    /// <see cref="CrashReportSubmission"/> allows it.
    /// </summary>
    /// <returns>The exit code of the process, which is always <see cref="ExitCode.Success"/>.</returns>
    public static int Run(CrashReporterStart start, BuildIdentity identity, IBrowserLauncher browserLauncher)
    {
        ArgumentNullException.ThrowIfNull(start);

        CrashReport report;
        try
        {
            report = CrashReportFile.Read(start.ReportPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException
            or ArgumentException or NotSupportedException)
        {
            CrashReportDialog.ShowUnreadable(start.ReportPath);
            return ExitCode.Success;
        }

        var submission = CrashReportSubmission.For(report, start, identity);
        CrashReportDialog.Show(report, start.ReportPath, browserLauncher, submission);
        submission.WaitForSending(s_sendingWait);

        return ExitCode.Success;
    }

    private static bool IsDevelopmentOption(string argument)
    {
        return argument.StartsWith("--dev-", StringComparison.Ordinal) && argument.Contains('=', StringComparison.Ordinal);
    }

    private static void AddOption(List<string> arguments, string name, string? value)
    {
        if (value is not null)
        {
            arguments.Add($"{name}={value}");
        }
    }
}
