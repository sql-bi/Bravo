using System;

namespace Bravo.Core.Features.AnalyzeModel;

internal static class AnalyzeModelErrors
{
    public static Error InvalidVpaxFile(Exception exception)
    {
        return new("analyze-model/invalid-vpax-file", "The file isn't a valid VPAX file.", exception);
    }
}
