namespace Bravo.Core.Settings;

internal sealed record ProxySettings
{
    public ProxyType Type { get; init; } = ProxyType.System;

    public bool UseDefaultCredentials { get; init; } = true;

    public string? Address { get; init => field = string.IsNullOrWhiteSpace(value) ? null : value; }

    public bool BypassOnLocal { get; init; } = true;

    /// <summary>
    /// The addresses that bypass the proxy, separated by semicolons.
    /// </summary>
    public string? BypassList { get; init => field = string.IsNullOrWhiteSpace(value) ? null : value; }
}
