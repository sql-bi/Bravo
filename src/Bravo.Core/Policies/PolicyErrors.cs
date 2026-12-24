using System;

namespace Bravo.Core.Policies;

internal static class PolicyErrors
{
    /// <summary>
    /// The policies can't be read. Don't treat them as not set: that would lift the organization's restrictions.
    /// </summary>
    public static Error ReadFailed(Exception exception)
    {
        return new("policies/read-failed", "The group policies can't be read.", exception);
    }
}
