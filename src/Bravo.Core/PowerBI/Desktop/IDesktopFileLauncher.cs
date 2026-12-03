namespace Bravo.Core.PowerBI.Desktop;

public interface IDesktopFileLauncher
{
    /// <summary>
    /// Asks Windows to open a Power BI Desktop file with the program that it associates with the extension
    /// <c>.pbix</c>, and returns without waiting for the program.
    /// </summary>
    /// <param name="path">A path that <see cref="DesktopFilePath.IsValid"/> accepts.</param>
    /// <exception cref="System.ArgumentException"><paramref name="path"/> is not valid.</exception>
    /// <exception cref="Errors.BravoException">
    /// <see cref="Errors.ErrorCode.DesktopReportOpenFailed"/>: the file does not exist, or Windows could not start
    /// the program.
    /// </exception>
    void Open(string path);
}
