namespace Bravo.Desktop.Shell;

/// <summary>
/// The app mode of Windows: the "default app mode" of the Windows color settings, light or dark, which
/// applications are expected to follow.
/// </summary>
/// <remarks>
/// It is not the Windows mode, a separate setting that colors the taskbar and the Start menu.
/// </remarks>
internal interface ISystemAppMode
{
    /// <summary>
    /// Whether the app mode is dark.
    /// </summary>
    /// <remarks>
    /// It is read from Windows at every call, because the user can change it while the application runs.
    /// </remarks>
    bool IsDark { get; }
}
