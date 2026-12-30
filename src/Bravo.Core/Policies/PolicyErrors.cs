using System;

namespace Bravo.Core.Policies;

internal static class PolicyErrors
{
    /// <summary>
    /// Returns the error for policies that can't be read. Never treat them as not set, because that would lift the
    /// organization's restrictions.
    /// </summary>
    public static Error ReadFailed(Exception exception)
    {
        return new("policies/read-failed", "The group policies can't be read.", exception);
    }

    /// <summary>
    /// Returns the error for a Power BI discovery address that can't be read. Never use the default address instead: it
    /// belongs to another cloud, which would receive the user's email address.
    /// </summary>
    public static Error DiscoveryAddressReadFailed(string source, Exception exception)
    {
        return new("policies/discovery-address-read-failed", "The Power BI discovery address can't be read.", exception)
        {
            Detail = $"{source}\n{exception.Message}",
        };
    }

    /// <summary>
    /// Returns the error for a Power BI discovery address that the organization has set wrongly. Never use the default
    /// address instead, for the same reason.
    /// </summary>
    public static Error InvalidDiscoveryAddress(string source, string value)
    {
        return new("policies/invalid-discovery-address", "The Power BI discovery address isn't valid.")
        {
            Detail = $"{source}\nPowerBIDiscoveryUrl: {value}",
        };
    }
}
