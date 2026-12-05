using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using Bravo.Platform.Windows.Policies;
using Microsoft.Win32;

namespace Bravo.Platform.Windows.Tests;

/// <summary>
/// A registry key for a single test, created under <c>HKEY_CURRENT_USER\Software\Bravo.Tests</c> and deleted
/// with its subkeys and values when the test ends. Tests use its subkeys as policy keys, so that no test reads
/// or writes the application's own registry keys.
/// </summary>
internal sealed class TemporaryRegistryKey : IDisposable
{
    private const string ParentName = @"Software\Bravo.Tests";

    private readonly List<string> _deniedNames = [];

    public TemporaryRegistryKey()
    {
        Name = $@"{ParentName}\{Guid.NewGuid():N}";
        CreateKey(Name);
    }

    /// <summary>
    /// Gets the path of the key under <c>HKEY_CURRENT_USER</c>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Returns the path of a subkey under <c>HKEY_CURRENT_USER</c>. The subkey isn't created.
    /// </summary>
    public string GetSubKeyName(string subKeyName)
    {
        return $@"{Name}\{subKeyName}";
    }

    /// <summary>
    /// Returns a subkey as a key for the policy reader. The subkey isn't created.
    /// </summary>
    public RegistryPolicyKey GetPolicyKey(string subKeyName)
    {
        return new RegistryPolicyKey(Registry.CurrentUser, GetSubKeyName(subKeyName));
    }

    public void SetValue(string subKeyName, string valueName, object value, RegistryValueKind kind)
    {
        using var key = Registry.CurrentUser.CreateSubKey(GetSubKeyName(subKeyName));
        key.SetValue(valueName, value, kind);
    }

    /// <summary>
    /// Creates a subkey with an access rule that denies the current user the right to query its values, as
    /// permissions that an administrator set incorrectly would. Opening the subkey for reading then fails.
    /// </summary>
    /// <returns>The path of the subkey under <c>HKEY_CURRENT_USER</c>.</returns>
    public string DenyRead(string subKeyName)
    {
        var name = GetSubKeyName(subKeyName);
        using var key = Registry.CurrentUser.CreateSubKey(name);
        var security = key.GetAccessControl();
        security.AddAccessRule(CreateDenyRule());
        key.SetAccessControl(security);
        _deniedNames.Add(name);

        return name;
    }

    public void Dispose()
    {
        // Deleting a key tree opens each key to enumerate its subkeys, which the deny rule prevents, so remove
        // the rule first.
        foreach (var name in _deniedNames)
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                name,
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
        DeleteParentIfEmpty();
    }

    // Another test process can delete the parent key, when it's empty, while this process creates a key under
    // it. Creating the key then fails because the parent key is marked for deletion, and succeeds once the
    // deletion has completed.
    private static void CreateKey(string name)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                Registry.CurrentUser.CreateSubKey(name).Dispose();
                return;
            }
            catch (IOException) when (attempt < 5)
            {
                Thread.Sleep(TimeSpan.FromMilliseconds(20));
            }
        }
    }

    private static RegistryAccessRule CreateDenyRule()
    {
        var user = WindowsIdentity.GetCurrent().User ?? throw new InvalidOperationException("The process has no user.");

        return new RegistryAccessRule(user, RegistryRights.QueryValues, AccessControlType.Deny);
    }

    // Another test, in this process or in another one, can add a subkey to the parent key or delete the parent
    // key at the same time. The parent key then stays until the last test deletes it.
    private static void DeleteParentIfEmpty()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKey(ParentName, throwOnMissingSubKey: false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
        }
    }
}
