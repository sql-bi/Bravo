using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Bravo.Core.Policies;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Policies;

/// <summary>
/// Reads the application policies from registry keys.
/// </summary>
/// <remarks>
/// The value names and the values are the ones that the administrative templates in <c>policies/</c> write and
/// that 1.0.x reads. Each policy is resolved on its own: the first key in the list that configures it wins. A
/// boolean policy is a <c>REG_DWORD</c> of 1 or 0, and the one string policy,
/// <c>CustomTemplatesOrganizationRepositoryPath</c>, is a <c>REG_SZ</c>. A value of any other type, or any other
/// number, counts as not configured in that key.
/// </remarks>
public static class RegistryPolicyReader
{
    // This is the key that the administrative templates of 1.0.x write. Do not change it: administrators would
    // have to deploy their policies again.
    /// <summary>
    /// The path of the policy key, in both <c>HKEY_LOCAL_MACHINE</c> and <c>HKEY_CURRENT_USER</c>.
    /// </summary>
    public const string KeyName = @"Software\Policies\SQLBI\Bravo\OptionSettings";

    /// <summary>
    /// The keys where administrators configure the policies, in order of precedence: the computer key in
    /// <c>HKEY_LOCAL_MACHINE</c>, then the user key in <c>HKEY_CURRENT_USER</c>.
    /// </summary>
    public static IReadOnlyList<RegistryPolicyKey> ApplicationKeys { get; } =
        [new(Registry.LocalMachine, KeyName), new(Registry.CurrentUser, KeyName)];

    /// <param name="keys">
    /// The keys to read, in order of precedence. A key that does not exist configures nothing.
    /// </param>
    /// <exception cref="PolicyReadException">A key exists but cannot be read.</exception>
    public static ApplicationPolicies Read(IReadOnlyList<RegistryPolicyKey> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var policies = ApplicationPolicies.None;
        foreach (var key in keys)
        {
            policies = ReadKey(key, policies);
        }

        return policies;
    }

    /// <summary>
    /// Reads from the key only the policies that are still not configured: a policy that an earlier key
    /// configured is kept.
    /// </summary>
    private static ApplicationPolicies ReadKey(RegistryPolicyKey location, ApplicationPolicies policies)
    {
        try
        {
            using var key = location.Root.OpenSubKey(location.Name);
            if (key is null)
            {
                return policies;
            }

            // UpdateChannel, which the templates of 1.0.x also write, is deliberately not read: releases have no
            // update channels.
            return new ApplicationPolicies
            {
                TelemetryEnabled = policies.TelemetryEnabled ?? ReadSwitch(key, "TelemetryEnabled"),
                UpdateCheckEnabled = policies.UpdateCheckEnabled ?? ReadSwitch(key, "UpdateCheckEnabled"),
                UseSystemBrowserForAuthentication =
                    policies.UseSystemBrowserForAuthentication ?? ReadSwitch(key, "UseSystemBrowserForAuthentication"),
                BuiltInTemplatesEnabled = policies.BuiltInTemplatesEnabled ?? ReadSwitch(key, "BuiltInTemplatesEnabled"),
                CustomTemplatesEnabled = policies.CustomTemplatesEnabled ?? ReadSwitch(key, "CustomTemplatesEnabled"),
                CustomTemplatesOrganizationRepositoryPath =
                    policies.CustomTemplatesOrganizationRepositoryPath ?? ReadText(key, "CustomTemplatesOrganizationRepositoryPath"),
            };
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            throw new PolicyReadException(location.FullName, exception);
        }
    }

    private static bool? ReadSwitch(RegistryKey key, string name)
    {
        // RegistryKey.GetValue returns a REG_DWORD as an int. A value of another type comes back as another .NET
        // type, for example a REG_QWORD of 1 as a long, and matches neither 1 nor 0.
        return key.GetValue(name) switch
        {
            1 => true,
            0 => false,
            _ => null,
        };
    }

    /// <summary>
    /// Returns the value of a <c>REG_SZ</c> exactly as written, including an empty string.
    /// </summary>
    /// <remarks>
    /// Only a <c>REG_SZ</c> counts, as in 1.0.x: a <c>REG_EXPAND_SZ</c> is treated as not configured.
    /// </remarks>
    private static string? ReadText(RegistryKey key, string name)
    {
        var value = key.GetValue(name, defaultValue: null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is not string text)
        {
            return null;
        }

        try
        {
            return key.GetValueKind(name) == RegistryValueKind.String ? text : null;
        }
        catch (IOException)
        {
            // The value was deleted between GetValue and GetValueKind, which a Group Policy refresh can cause.
            // Treat it as not configured.
            return null;
        }
    }
}
