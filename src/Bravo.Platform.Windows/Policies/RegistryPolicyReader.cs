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
            };
        }
        catch (Exception exception) when (exception is IOException or SecurityException or UnauthorizedAccessException)
        {
            return PolicyErrors.ReadFailed(exception);
        }
    }

    private static bool? ReadPolicy(string name, RegistryKey? computerKey, RegistryKey? userKey)
    {
        return ReadBoolean(computerKey, name) ?? ReadBoolean(userKey, name);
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
