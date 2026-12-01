using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using Bravo.Platform.Windows.Policies;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Tests;

/// <summary>
/// A registry key for one test under <c>HKEY_CURRENT_USER\Software\Bravo.Tests</c>, deleted with its subkeys and
/// values when the test ends. No test reads or writes a registry key of the application or of its policies.
/// </summary>
internal sealed class TemporaryRegistryKey : IDisposable
{
    private const string ParentName = @"Software\Bravo.Tests";

    private readonly List<string> _deniedNames = [];

    public TemporaryRegistryKey()
    {
        Name = $@"{ParentName}\{Guid.NewGuid():N}";
        Registry.CurrentUser.CreateSubKey(Name).Dispose();
    }

    /// <summary>
    /// The path of the key under <c>HKEY_CURRENT_USER</c>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Returns a subkey of this key as a <see cref="RegistryPolicyKey"/>, the type that the policy reader takes.
    /// The subkey is not created.
    /// </summary>
    public RegistryPolicyKey PolicyKey(string subKeyName)
    {
        return new RegistryPolicyKey(Registry.CurrentUser, SubKeyPath(subKeyName));
    }

    public void SetValue(string subKeyName, string valueName, object value, RegistryValueKind kind)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SubKeyPath(subKeyName));
        key.SetValue(valueName, value, kind);
    }

    /// <summary>
    /// Creates a subkey of this key with an access rule that denies the current user the right to query its
    /// values, as permissions misconfigured by an administrator would. Opening the subkey for reading then fails.
    /// </summary>
    /// <returns>The path of the subkey under <c>HKEY_CURRENT_USER</c>.</returns>
    public string DenyReading(string subKeyName)
    {
        var path = SubKeyPath(subKeyName);
        using var key = Registry.CurrentUser.CreateSubKey(path);
        var security = key.GetAccessControl();
        security.AddAccessRule(CreateDenyRule());
        key.SetAccessControl(security);
        _deniedNames.Add(path);

        return path;
    }

    public void Dispose()
    {
        // A key with the deny rule cannot be deleted, because deleting a key tree first opens the key to enumerate
        // its subkeys. The deny rule is therefore removed first.
        foreach (var path in _deniedNames)
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                path,
                RegistryKeyPermissionCheck.ReadWriteSubTree,
                RegistryRights.ReadPermissions | RegistryRights.ChangePermissions);
            if (key is null)
            {
                continue;
            }

            var security = key.GetAccessControl();
            security.RemoveAccessRuleSpecific(CreateDenyRule());
            key.SetAccessControl(security);
        }

        Registry.CurrentUser.DeleteSubKeyTree(Name, throwOnMissingSubKey: false);
        RemoveEmptyParent();
    }

    private static RegistryAccessRule CreateDenyRule()
    {
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The process has no user.");
        return new RegistryAccessRule(user, RegistryRights.QueryValues, AccessControlType.Deny);
    }

    // Another test, in this process or in another one, may add a subkey or delete the parent key at the same time.
    // The deletion then fails, or finds the parent key already deleted. A parent key that could not be deleted
    // stays until the last test deletes it.
    private static void RemoveEmptyParent()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKey(ParentName, throwOnMissingSubKey: false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
        }
    }

    private string SubKeyPath(string subKeyName)
    {
        return $@"{Name}\{subKeyName}";
    }
}
