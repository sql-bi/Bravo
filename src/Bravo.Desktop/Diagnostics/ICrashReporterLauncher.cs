using Bravo.Desktop.Development;

namespace Bravo.Desktop.Diagnostics;

/// <summary>
/// Starts the crash reporter: a new process of the application's executable that shows a crash report.
/// </summary>
internal interface ICrashReporterLauncher
{
    /// <summary>
    /// Starts the crash reporter for the report at <paramref name="reportPath"/> and returns without waiting for
    /// it. <paramref name="development"/> holds the development options of the crashed process, which are passed
    /// on to the reporter. Returns <see langword="false"/> if the reporter could not be started.
    /// </summary>
    bool TryStart(string reportPath, DevelopmentOptions development);
}
