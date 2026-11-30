namespace Bravo.Desktop.Development;

/// <summary>
/// The place where a development build throws an unhandled exception when its command line has
/// <c>--dev-crash</c>. Tests use it to check what a crash at that place leaves behind.
/// </summary>
internal enum DevelopmentCrash
{
    /// <summary>
    /// While the host starts.
    /// </summary>
    Start,

    /// <summary>
    /// On the UI thread, once the main window is shown.
    /// </summary>
    Window,

    /// <summary>
    /// On a new background thread.
    /// </summary>
    Thread,

    /// <summary>
    /// In a background service, once the main window is shown. The failure stops the host.
    /// </summary>
    Service,

    /// <summary>
    /// In a task that no code awaits. The exception is logged, and the application keeps running.
    /// </summary>
    Unobserved,
}
