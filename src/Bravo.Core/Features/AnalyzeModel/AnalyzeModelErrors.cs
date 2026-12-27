using System;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class AnalyzeModelErrors
{
    /// <summary>
    /// The page never gets this error, because only the save dialog shows it.
    /// </summary>
    public static Error DictionaryExists { get; } = new(
        "analyze-model/dictionary-exists",
        "A dictionary (.dict) already exists for a file with this name")
    {
        Detail = "Bravo does not overwrite existing dictionaries, as doing so would make the associated file impossible "
            + "to deobfuscate. Choose a different name.",
    };

    public static Error DeobfuscationFailed(Exception exception)
    {
        return new("analyze-model/deobfuscation-failed", "Bravo can't deobfuscate the VPAX file.", exception);
    }

    public static Error InvalidVpaxFile(Exception exception)
    {
        return new("analyze-model/invalid-vpax-file", "The file isn't a valid VPAX file.", exception);
    }

    public static Error ObfuscationFailed(Exception exception)
    {
        return new("analyze-model/obfuscation-failed", "Bravo can't obfuscate the VPAX file.", exception);
    }

    public static Error SaveFailed(Exception exception)
    {
        return new("analyze-model/save-failed", "Bravo can't save the VPAX file.", exception);
    }
}
