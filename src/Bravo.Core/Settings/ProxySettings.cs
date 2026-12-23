namespace Bravo.Core.Settings;

internal sealed record ProxySettings
{
    public ProxyType Type { get; init; } = ProxyType.System;

    public bool UseDefaultCredentials { get; init; } = true;

    public string? Address { get; init => field = NullIfBlank(value); }

    public bool BypassOnLocal { get; init; } = true;

    /// <summary>
    /// The addresses that bypass the proxy: regular expressions separated by semicolons, such as
    /// <c>.*\.contoso\.com;192\.168\..*</c>.
    /// </summary>
    public string? BypassList { get; init => field = NullIfBlank(value); }

    /// <summary>
    /// Returns <see langword="null"/> for an empty value, which is what the page sends for a field that isn't set.
    /// </summary>
    private static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
