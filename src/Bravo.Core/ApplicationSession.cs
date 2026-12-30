using System;

namespace Bravo.Core;

/// <summary>
/// Represents one run of Bravo.
/// </summary>
internal sealed class ApplicationSession
{
    /// <summary>
    /// Gets an ID that is different every time Bravo starts.
    /// </summary>
    public Guid Id { get; } = Guid.NewGuid();

    /// <summary>
    /// Gets the application name for connections to Analysis Services engines. It appears in their traces, where the ID
    /// identifies the run of Bravo that sent a query.
    /// </summary>
    public string ApplicationName => $"Bravo-{Id}";
}
