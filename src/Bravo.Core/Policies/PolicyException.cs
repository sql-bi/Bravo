using System;

namespace Bravo.Core.Policies;

internal sealed class PolicyException : Exception
{
    private PolicyException(PolicyError error, string message, Exception innerException)
        : base(message, innerException)
    {
        Error = error;
    }

    public PolicyError Error { get; }

    public static PolicyException ReadFailed(string location, Exception innerException)
    {
        return new(PolicyError.ReadFailed, $"The group policies in {location} can't be read.", innerException);
    }
}
