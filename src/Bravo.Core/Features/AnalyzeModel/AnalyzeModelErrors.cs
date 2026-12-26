using System;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class AnalyzeModelErrors
{
    public static Error InvalidVpaxFile(Exception exception)
    {
        return new("analyze-model/invalid-vpax-file", "The file isn't a valid VPAX file.", exception);
    }

    public static Error SaveFailed(Exception exception)
    {
        return new("analyze-model/save-failed", "Bravo can't save the VPAX file.", exception);
    }
}
