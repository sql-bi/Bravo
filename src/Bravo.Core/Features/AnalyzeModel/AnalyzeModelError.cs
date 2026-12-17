namespace Bravo.Core.Features.AnalyzeModel;

internal enum AnalyzeModelError
{
    /// <summary>
    /// The file isn't a VPAX file, is damaged, or lacks something that Analyze Model reads, such as a table's name.
    /// </summary>
    InvalidVpaxFile,
}
