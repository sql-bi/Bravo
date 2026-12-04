using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Bravo.Core.Errors;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.PowerBI.Service;

// Microsoft tells administrators of a US Government cloud to set this registry value so that Power BI Desktop
// contacts their cloud's service instead of the commercial cloud's:
// https://learn.microsoft.com/fabric/enterprise/powerbi/service-government-us-overview#sign-in-to-power-bi-for-us-government
// The application reads the same value, so one computer setting covers both programs.
/// <summary>
/// Reads the <c>PowerBIDiscoveryUrl</c> registry value: the Power BI service address that an administrator
/// configured for this computer's discovery requests.
/// </summary>
internal static class PowerBIDiscoveryRegistry
{
    private const string ValueName = "PowerBIDiscoveryUrl";

    // The policy key comes first, so a value deployed by policy overrides one written by a setup program or by a
    // user with administrator rights.
    private const string PolicyKeyName = @"SOFTWARE\Policies\Microsoft\Microsoft Power BI";
    private const string KeyName = @"SOFTWARE\Microsoft\Microsoft Power BI";

    /// <summary>
    /// Returns the value from <c>HKEY_LOCAL_MACHINE</c>, or <see langword="null"/> if it isn't configured.
    /// </summary>
    /// <exception cref="BravoException">
    /// <see cref="ErrorCode.ServiceRequestFailed"/>: a key exists but can't be read.
    /// </exception>
    public static string? ReadAddress()
    {
        // The value can be in the 64-bit or the 32-bit registry view, depending on the program that wrote it.
        // Read both, the 64-bit view first.
        using var view64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var view32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);

        return ReadAddress([view64, view32]);
    }

    /// <summary>
    /// Returns the first configured value under <paramref name="roots"/>, read in order.
    /// </summary>
    internal static string? ReadAddress(IReadOnlyList<RegistryKey> roots)
    {
        try
        {
            foreach (var root in roots)
            {
                if (ReadValue(root, PolicyKeyName) is { } policyValue)
                {
                    return policyValue;
                }

                if (ReadValue(root, KeyName) is { } value)
                {
                    return value;
                }
            }

            return null;
        }
        catch (Exception exception) when (exception is SecurityException or IOException or UnauthorizedAccessException)
        {
            // Don't treat an unreadable value as "not configured". The request would go to the commercial cloud
            // from a computer that an organization configured for another one.
            throw new BravoException(
                ErrorCode.ServiceRequestFailed,
                "The Power BI service address configured for this computer, PowerBIDiscoveryUrl, cannot be read "
                + "from the registry.",
                exception);
        }
    }

    private static string? ReadValue(RegistryKey root, string keyName)
    {
        using var key = root.OpenSubKey(keyName);

        return key?.GetValue(ValueName) is string { Length: > 0 } value ? value : null;
    }
}
