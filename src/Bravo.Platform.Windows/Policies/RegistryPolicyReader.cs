using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Bravo.Core.Policies;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// Reads the application policies from the registry.
/// </summary>
/// <remarks>
/// The value names and values are the ones that the administrative templates in <c>policies/</c> write. Each
/// policy is read on its own, from the first key that configures it. A Boolean policy is a <c>REG_DWORD</c>
/// value of 1 or 0. The only string policy, <c>CustomTemplatesOrganizationRepositoryPath</c>, is a
/// <c>REG_SZ</c> value. A value of any other type, or any other number, doesn't configure the policy in that
/// key, and the reader logs a warning for it.
/// </remarks>
public static partial class RegistryPolicyReader
{
    // Administrators have deployed policies to this key, so it must never change.
    /// <summary>
    /// The path of the policy key, which is the same in <c>HKEY_LOCAL_MACHINE</c> and
    /// <c>HKEY_CURRENT_USER</c>.
    /// </summary>
    public const string KeyName = @"Software\Policies\SQLBI\Bravo\OptionSettings";

    /// <summary>
    /// Reads the policies from the specified registry keys.
    /// </summary>
    /// <param name="keys">
    /// The keys to read, in order of precedence. A key that doesn't exist configures no policy.
    /// </param>
    /// <param name="logger">The logger that receives a warning for each value that isn't valid.</param>
    /// <exception cref="PolicyReadException">A key exists but can't be read.</exception>
    public static ApplicationPolicies Read(IEnumerable<RegistryPolicyKey> keys, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(logger);

        var policies = ApplicationPolicies.None;
        foreach (var key in keys)
        {
            policies = ReadKey(key, policies, logger);
        }

        return policies;
    }

    // Reads only the policies that no earlier key configured.
    private static ApplicationPolicies ReadKey(RegistryPolicyKey policyKey, ApplicationPolicies policies, ILogger logger)
    {
        try
        {
            using var key = policyKey.Root.OpenSubKey(policyKey.Name);
            if (key is null)
            {
                return policies;
            }

            // The templates can also have written an UpdateChannel value. It isn't read, because releases
            // have no update channels.
            return new ApplicationPolicies
            {
                TelemetryEnabled = policies.TelemetryEnabled ?? ReadBoolean(key, "TelemetryEnabled", logger),
                UpdateCheckEnabled = policies.UpdateCheckEnabled ?? ReadBoolean(key, "UpdateCheckEnabled", logger),
                UseSystemBrowserForAuthentication = policies.UseSystemBrowserForAuthentication
                    ?? ReadBoolean(key, "UseSystemBrowserForAuthentication", logger),
                BuiltInTemplatesEnabled = policies.BuiltInTemplatesEnabled ?? ReadBoolean(key, "BuiltInTemplatesEnabled", logger),
                CustomTemplatesEnabled = policies.CustomTemplatesEnabled ?? ReadBoolean(key, "CustomTemplatesEnabled", logger),
                CustomTemplatesOrganizationRepositoryPath = policies.CustomTemplatesOrganizationRepositoryPath
                    ?? ReadString(key, "CustomTemplatesOrganizationRepositoryPath", logger),
            };
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            // OpenSubKey returns null for a key that doesn't exist and throws SecurityException for a key that
            // the user isn't allowed to read.
            throw new PolicyReadException(policyKey.FullName, exception);
        }
    }

    private static bool? ReadBoolean(RegistryKey key, string name, ILogger logger)
    {
        // GetValue returns a REG_DWORD value as an Int32. A value of another type has another .NET type, such
        // as Int64 for a REG_QWORD value of 1, and matches neither number.
        switch (key.GetValue(name))
        {
            case 1:
                return true;
            case 0:
                return false;
            case null:
                return null;
            default:
                Log.InvalidValue(logger, name, key.Name, "a REG_DWORD value of 1 or 0");
                return null;
        }
    }

    // Returns a REG_SZ value exactly as written, including an empty string. A REG_EXPAND_SZ value doesn't
    // configure the policy.
    private static string? ReadString(RegistryKey key, string name, ILogger logger)
    {
        var value = key.GetValue(name, defaultValue: null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
        {
            return null;
        }

        try
        {
            if (value is string text && key.GetValueKind(name) == RegistryValueKind.String)
            {
                return text;
            }
        }
        catch (IOException)
        {
            // The value was deleted between the two calls, which a Group Policy refresh can cause.
            return null;
        }

        Log.InvalidValue(logger, name, key.Name, "a REG_SZ value");

        return null;
    }

    private static partial class Log
    {
        [LoggerMessage(
            EventId = 1,
            Level = LogLevel.Warning,
            Message = "The policy value '{ValueName}' in the registry key '{KeyName}' is ignored because it isn't {Expected}.")]
        public static partial void InvalidValue(ILogger logger, string valueName, string keyName, string expected);
    }
}
