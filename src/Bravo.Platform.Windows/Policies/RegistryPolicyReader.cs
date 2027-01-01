using System;
using System.IO;
using System.Security;
using Bravo.Core;
using Bravo.Core.Policies;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// Reads the group policies from the registry. Don't change the key, the names or the values, because companies have
/// used them since Bravo 1.x.
/// </summary>
internal sealed class RegistryPolicyReader : IPolicyReader
{
    private const string KeyPath = @"Software\Policies\SQLBI\Bravo\OptionSettings";

    // Power BI Desktop reads the same value. The last two keys are for its 32-bit version, which may be the only one on
    // the computer.
    private static readonly string[] s_powerBIKeyPaths =
    [
        @"Software\Policies\Microsoft\Microsoft Power BI",
        @"Software\Microsoft\Microsoft Power BI",
        @"Software\WOW6432Node\Policies\Microsoft\Microsoft Power BI",
        @"Software\WOW6432Node\Microsoft\Microsoft Power BI",
    ];

    public Result<ApplicationPolicies> Read()
    {
        return Read(Registry.LocalMachine, Registry.CurrentUser);
    }

    internal static Result<ApplicationPolicies> Read(RegistryKey localMachine, RegistryKey currentUser)
    {
        try
        {
            using var computerKey = localMachine.OpenSubKey(KeyPath);
            using var userKey = currentUser.OpenSubKey(KeyPath);

            return new ApplicationPolicies
            {
                TelemetryEnabled = ReadPolicy("TelemetryEnabled", computerKey, userKey),
                UpdateCheckEnabled = ReadPolicy("UpdateCheckEnabled", computerKey, userKey),
                UseSystemBrowserForAuthentication =
                    ReadPolicy("UseSystemBrowserForAuthentication", computerKey, userKey),
                BuiltInTemplatesEnabled = ReadPolicy("BuiltInTemplatesEnabled", computerKey, userKey),
                CustomTemplatesEnabled = ReadPolicy("CustomTemplatesEnabled", computerKey, userKey),
                CustomTemplatesOrganizationRepositoryPath =
                    ReadText("CustomTemplatesOrganizationRepositoryPath", computerKey, userKey),
                PowerBIDiscoveryAddress = ReadPowerBIDiscoveryAddress(localMachine),
            };
        }
        catch (Exception exception) when (IsRegistryError(exception))
        {
            return PolicyErrors.ReadFailed(exception);
        }
    }

    private static bool IsRegistryError(Exception exception)
    {
        return exception is IOException or SecurityException or UnauthorizedAccessException;
    }

    private static bool? ReadPolicy(string name, RegistryKey? computerKey, RegistryKey? userKey)
    {
        return ReadBoolean(computerKey, name) ?? ReadBoolean(userKey, name);
    }

    private static string? ReadText(string name, RegistryKey? computerKey, RegistryKey? userKey)
    {
        // In a REG_EXPAND_SZ value, GetValue replaces variables such as %USERPROFILE%. Bravo 1.x ignored those values.
        var text = computerKey?.GetValue(name) as string ?? userKey?.GetValue(name) as string;

        // As in Bravo 1.x, an empty value for the computer hides the one for the user.
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    /// <summary>
    /// Returns the first value that isn't empty, even if it isn't a valid address or isn't text. Skipping a wrong value
    /// would hide the mistake and could send the user to another cloud. For the same reason, stops at a key that can't
    /// be read. Either error only keeps the user from signing in, while the rest of Bravo works.
    /// </summary>
    private static Result<Uri>? ReadPowerBIDiscoveryAddress(RegistryKey localMachine)
    {
        foreach (var path in s_powerBIKeyPaths)
        {
            var source = $@"{localMachine.Name}\{path}";
            try
            {
                using var key = localMachine.OpenSubKey(path);
                var value = key?.GetValue("PowerBIDiscoveryUrl")?.ToString();
                if (!string.IsNullOrEmpty(value))
                {
                    return Uri.TryCreate(value, UriKind.Absolute, out var address) && address.IsHttps
                        ? address
                        : PolicyErrors.InvalidDiscoveryAddress(source, value);
                }
            }
            catch (Exception exception) when (IsRegistryError(exception))
            {
                return PolicyErrors.DiscoveryAddressReadFailed(source, exception);
            }
        }

        return null;
    }

    private static bool? ReadBoolean(RegistryKey? key, string name)
    {
        // Only a DWORD comes back as an int. As in Bravo 1.x, any other type or number counts as not set.
        return key?.GetValue(name) switch
        {
            0 => false,
            1 => true,
            _ => null,
        };
    }
}
