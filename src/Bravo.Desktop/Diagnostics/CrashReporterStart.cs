using Bravo.Desktop.Development;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// The parsed command line of the crash reporter.
/// </summary>
/// <param name="ReportPath">The path of the crash report file.</param>
/// <param name="Development">
/// The development options of the process that crashed, set only in a development build: the data folder, the
/// policy key and the telemetry endpoint that the reporter uses.
/// </param>
internal sealed record CrashReporterStart(string ReportPath, DevelopmentOptions Development);
