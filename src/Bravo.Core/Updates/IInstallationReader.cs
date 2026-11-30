namespace Bravo.Core.Updates;

public interface IInstallationReader
{
    /// <summary>
    /// Returns how the running copy of the application was installed. Returns <see cref="Installation.None"/>
    /// when no installation record names the folder of the running copy, or the record cannot be read.
    /// </summary>
    Installation Read();

    /// <summary>
    /// Reads whether the installation of the copy that runs chose to send telemetry: what the settings of a user
    /// who has none start from. Null when the copy was not installed, or its installation recorded no choice
    /// that can be read.
    /// </summary>
    bool? ReadTelemetryEnabled();
}
