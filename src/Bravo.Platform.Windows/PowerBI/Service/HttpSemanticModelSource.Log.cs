using Microsoft.Extensions.Logging;

namespace Bravo.Platform.Windows.PowerBI.Service;

public sealed partial class HttpSemanticModelSource
{
    // Counts only: the names of an organization's models and workspaces must not reach the log.
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "The Power BI service listed {ModelCount} semantic models. {SkippedCount} more were skipped because their workspace is not in the workspace list or they have no ID or name.")]
    private partial void LogModelsListed(int modelCount, int skippedCount);
}
