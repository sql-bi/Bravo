using System;
using System.Globalization;
using System.IO;
using System.Security;
using Bravo.Core.Updates;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Updates;

/// <summary>
/// Reads how the running copy of the application was installed, from the <c>installFolder</c> registry value
/// that each installer package writes: in <c>HKEY_LOCAL_MACHINE</c> for the per-machine package, in
/// <c>HKEY_CURRENT_USER</c> for the per-user package.
/// </summary>
/// <remarks>
/// A value counts only if it is the folder of the running copy, because another copy may be installed as well.
/// </remarks>
/// <param name="applicationFolder">The folder of the running copy.</param>
public sealed class RegistryInstallationReader(string applicationFolder) : IInstallationReader
{
    private const string KeyName = @"Software\SQLBI\Bravo";
    private const string FolderValueName = "installFolder";
    private const string TelemetryValueName = "applicationTelemetryEnabled";

    private readonly string _applicationFolder = applicationFolder;

    public Installation Read()
    {
        var machineFolder = ReadText(Registry.LocalMachine, FolderValueName);
        var userFolder = ReadText(Registry.CurrentUser, FolderValueName);

        return Classify(machineFolder, userFolder, _applicationFolder);
    }

    /// <summary>
    /// Reads the <c>applicationTelemetryEnabled</c> registry value in the hive where the running copy is
    /// installed, per machine or per user, as 1.0.x does.
    /// </summary>
    public bool? ReadTelemetryEnabled()
    {
        var root = Read() switch
        {
            Installation.PerMachine => Registry.LocalMachine,
            Installation.PerUser => Registry.CurrentUser,
            _ => null,
        };
        if (root is null)
        {
            return null;
        }

        var text = ReadText(root, TelemetryValueName);

        return text is null ? null : IsTelemetryEnabled(text);
    }

    /// <summary>
    /// Determines how <paramref name="applicationFolder"/> was installed from the two <c>installFolder</c>
    /// values.
    /// </summary>
    /// <remarks>
    /// The per-machine value is checked first, as in 1.0.x.
    /// </remarks>
    internal static Installation Classify(string? machineFolder, string? userFolder, string applicationFolder)
    {
        if (IsSameFolder(machineFolder, applicationFolder))
        {
            return Installation.PerMachine;
        }

        if (IsSameFolder(userFolder, applicationFolder))
        {
            return Installation.PerUser;
        }

        return Installation.None;
    }

    /// <summary>
    /// Parses the recorded telemetry choice: an integer other than zero means enabled, and any other string
    /// means disabled.
    /// </summary>
    /// <remarks>
    /// The installer packages write <c>1</c> for enabled.
    /// </remarks>
    internal static bool IsTelemetryEnabled(string text)
    {
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number != 0;
    }

    /// <summary>
    /// Returns the value if it is a <c>REG_SZ</c>: a value of any other type, including <c>REG_EXPAND_SZ</c>, is
    /// treated as missing, as in 1.0.x.
    /// </summary>
    private static string? ReadText(RegistryKey root, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(KeyName);
            return key?.GetValue(valueName) is string text && key.GetValueKind(valueName) == RegistryValueKind.String ? text : null;
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsSameFolder(string? recorded, string applicationFolder)
    {
        if (string.IsNullOrWhiteSpace(recorded))
        {
            return false;
        }

        try
        {
            // Windows Installer writes the folder with a trailing separator, and Windows paths are case-insensitive.
            return string.Equals(Normalize(recorded), Normalize(applicationFolder), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static string Normalize(string folder)
    {
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder.Trim()));
    }
}
