namespace Bravo.Core.Updates;

/// <summary>
/// Plays the system sound that announces a newer release.
/// </summary>
public interface ISystemBeep
{
    /// <summary>
    /// Plays the Default Beep sound of the user's sound scheme.
    /// </summary>
    void Play();
}
