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
}
