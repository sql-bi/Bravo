namespace Bravo.Core.Hosting;

/// <summary>
/// Reads the information that the MSI package recorded when it installed the running application.
/// </summary>
public interface IInstallationReader
{
    /// <summary>
    /// Reads the installation context of the running application.
    /// </summary>
    /// <returns>
    /// <see cref="InstallationContext.None"/> if no installation refers to the application directory, or if the
    /// recorded information can't be read.
    /// </returns>
    InstallationContext ReadContext();

    /// <summary>
    /// Reads the telemetry choice that was made during installation. It becomes the initial telemetry setting
    /// for a user who has no settings yet.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> if the application wasn't installed by an MSI package, or if no readable choice
    /// was recorded.
    /// </returns>
    bool? ReadTelemetryEnabled();
}
