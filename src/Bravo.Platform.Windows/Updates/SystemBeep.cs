using Bravo.Core.Updates;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Bravo.Platform.Windows.Updates;

/// <summary>
/// Plays the Default Beep sound with <c>MessageBeep</c>, as <c>System.Media.SystemSounds.Beep</c> does.
/// </summary>
public sealed class SystemBeep : ISystemBeep
{
    public void Play()
    {
        // MessageBeep queues the sound and returns at once. If it can't play the sound, it falls back to the
        // default sound and then to a simple tone, so there's nothing left to do if it fails.
        _ = PInvoke.MessageBeep(MESSAGEBOX_STYLE.MB_OK);
    }
}
