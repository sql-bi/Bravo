using System;

namespace Bravo.Core.Vpax;

internal static class VpaxErrors
{
    /// <summary>
    /// The page never gets this error, because only the save dialog shows it.
    /// </summary>
    public static Error DictionaryExists { get; } = new(
        "vpax/dictionary-exists",
        "A dictionary (.dict) already exists for a file with this name")
    {
        Detail = "Bravo does not overwrite existing dictionaries, as doing so would make the associated file impossible "
            + "to deobfuscate. Choose a different name.",
    };

    public static Error DeobfuscationFailed(Exception exception)
    {
        return new("vpax/deobfuscation-failed", "Bravo can't deobfuscate the VPAX file.", exception);
    }

    public static Error InvalidVpaxFile(Exception exception)
    {
        return new("vpax/invalid-file", "The file isn't a valid VPAX file.", exception);
    }

    public static Error ObfuscationFailed(Exception exception)
    {
        return new("vpax/obfuscation-failed", "Bravo can't obfuscate the VPAX file.", exception);
    }

    public static Error SaveFailed(Exception exception)
    {
        return new("vpax/save-failed", "Bravo can't save the VPAX file.", exception);
    }
}
