namespace Bravo.Core.Updates;

public interface IInstallationReader
{
    /// <summary>
    /// Returns how the running copy of the application was installed, or <see cref="Installation.None"/> when no
    /// installation record names the folder of the running copy or the record cannot be read.
    /// </summary>
    Installation Read();

    /// <summary>
    /// Returns whether the installation of the running copy chose to send telemetry, or <see langword="null"/>
    /// when the copy was not installed or its installation recorded no choice that can be read.
    /// </summary>
    /// <remarks>
    /// The value is the initial telemetry setting of a user who has no settings yet.
    /// </remarks>
    bool? ReadTelemetryEnabled();
}
