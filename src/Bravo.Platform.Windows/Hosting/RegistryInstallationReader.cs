using System;
using System.Globalization;
using System.IO;
using System.Security;
using Bravo.Core.Hosting;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Hosting;

/// <summary>
/// Reads the values that the MSI packages write to the <c>Software\SQLBI\Bravo</c> registry key. The
/// per-machine package writes to <c>HKEY_LOCAL_MACHINE</c> and the per-user package to <c>HKEY_CURRENT_USER</c>.
/// </summary>
/// <remarks>
/// Another copy of the application might also be installed, so a key is used only if its <c>installFolder</c>
/// value matches the application directory.
/// </remarks>
public sealed class RegistryInstallationReader(BravoHostEnvironment environment) : IInstallationReader
{
    private const string KeyName = @"Software\SQLBI\Bravo";
    private const string DirectoryValueName = "installFolder";
    private const string TelemetryValueName = "applicationTelemetryEnabled";

    private readonly string _applicationDirectory = environment.ContentRootPath;

    public InstallationContext ReadContext()
    {
        var machineDirectory = ReadString(Registry.LocalMachine, DirectoryValueName);
        var userDirectory = ReadString(Registry.CurrentUser, DirectoryValueName);

        return GetContext(machineDirectory, userDirectory, _applicationDirectory);
    }

    public bool? ReadTelemetryEnabled()
    {
        var root = ReadContext() switch
        {
            InstallationContext.PerMachine => Registry.LocalMachine,
            InstallationContext.PerUser => Registry.CurrentUser,
            _ => null,
        };
        if (root is null)
        {
            return null;
        }

        var value = ReadString(root, TelemetryValueName);

        return value is null ? null : ParseTelemetryEnabled(value);
    }

    /// <summary>
    /// Returns the context whose <c>installFolder</c> value matches <paramref name="applicationDirectory"/>. If
    /// both match, the per-machine installation takes precedence.
    /// </summary>
    internal static InstallationContext GetContext(
        string? machineDirectory,
        string? userDirectory,
        string applicationDirectory)
    {
        if (IsSameDirectory(machineDirectory, applicationDirectory))
        {
            return InstallationContext.PerMachine;
        }

        if (IsSameDirectory(userDirectory, applicationDirectory))
        {
            return InstallationContext.PerUser;
        }

        return InstallationContext.None;
    }

    /// <summary>
    /// Parses the recorded telemetry choice. A nonzero integer means enabled, and any other text means
    /// disabled. The packages write <c>1</c> for enabled.
    /// </summary>
    internal static bool ParseTelemetryEnabled(string value)
    {
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number != 0;
    }

    // Accept only REG_SZ values. Any other type, including REG_EXPAND_SZ, is treated as a missing value.
    private static string? ReadString(RegistryKey root, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(KeyName);
            if (key?.GetValue(valueName) is string value && key.GetValueKind(valueName) == RegistryValueKind.String)
            {
                return value;
            }

            return null;
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsSameDirectory(string? recorded, string applicationDirectory)
    {
        if (string.IsNullOrWhiteSpace(recorded))
        {
            return false;
        }

        try
        {
            // Windows Installer writes the directory with a trailing separator.
            return string.Equals(Normalize(recorded), Normalize(applicationDirectory), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static string Normalize(string directory)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory.Trim()));
    }
}
