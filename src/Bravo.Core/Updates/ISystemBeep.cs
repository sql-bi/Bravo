namespace Bravo.Core.Updates;

public interface ISystemBeep
{
    /// <summary>
    /// Plays the default system sound: on Windows, the Default Beep sound of the user's sound scheme.
    /// </summary>
    void Play();
}
