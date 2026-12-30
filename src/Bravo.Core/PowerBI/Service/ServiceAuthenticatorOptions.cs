using System;

namespace Bravo.Core.PowerBI.Service;

internal sealed class ServiceAuthenticatorOptions
{
    /// <summary>
    /// Gets or sets the function that returns the handle of the window behind the sign-in window. It can be called on
    /// any thread.
    /// </summary>
    public Func<nint> GetParentWindow { get; set; } = () => 0;
}
