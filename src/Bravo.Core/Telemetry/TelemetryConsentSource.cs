namespace Bravo.Core.Telemetry;

// The member names are part of the log messages "Telemetry is on: {Source}." and "Telemetry is off: {Source}."
// of HostExceptionTelemetry. installer/tests/Test-Packages.ps1 searches the log for "Telemetry is off: Policy.".
/// <summary>
/// What decided whether telemetry is enabled.
/// </summary>
public enum TelemetryConsentSource
{
    /// <summary>
    /// The <c>TelemetryEnabled</c> policy, which overrides the user setting.
    /// </summary>
    Policy,

    /// <summary>
    /// The user setting, which decides when the policy is not configured.
    /// </summary>
    Option,
}
