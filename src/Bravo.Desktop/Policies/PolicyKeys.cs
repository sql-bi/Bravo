using System;
using System.Collections.Generic;
using Bravo.Desktop.Development;
using Bravo.Platform.Windows.Policies;
using Microsoft.Win32;

namespace Bravo.Desktop.Policies;

internal static class PolicyKeys
{
    /// <summary>
    /// Returns the registry keys that this build reads its policies from.
    /// </summary>
    /// <remarks>
    /// A release build reads <see cref="RegistryPolicyReader.ApplicationKeys"/>. A development build reads only the
    /// key passed with <c>--dev-policy-key</c>, or no key at all, so that the policies configured on the machine
    /// never affect a test.
    /// </remarks>
    public static IReadOnlyList<RegistryPolicyKey> For(BuildIdentity identity, DevelopmentOptions development)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(development);

        if (!identity.IsDevelopmentBuild)
        {
            return RegistryPolicyReader.ApplicationKeys;
        }

        if (development.PolicyKeyName is { } keyName)
        {
            return [new RegistryPolicyKey(Registry.CurrentUser, keyName)];
        }

        return [];
    }
}
