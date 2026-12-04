namespace Bravo.Desktop.Development;

/// <summary>
/// Specifies where a development build throws an unhandled exception when <c>--dev-crash</c> is on the command
/// line. Tests use this option to check what a crash at that location leaves behind.
/// </summary>
internal enum DevelopmentCrash
{
    /// <summary>
    /// While the host is starting.
    /// </summary>
    Start,

    /// <summary>
    /// On the UI thread, after the main window is shown.
    /// </summary>
    Window,

    /// <summary>
    /// On a new background thread.
    /// </summary>
    Thread,

    /// <summary>
    /// In a background service, after the main window is shown. The failure stops the host.
    /// </summary>
    Service,

    /// <summary>
    /// In a task that is never awaited. The application keeps running.
    /// </summary>
    Unobserved,
}
