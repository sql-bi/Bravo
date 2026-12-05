using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bravo.Core.Settings;

/// <summary>
/// The user's proxy settings.
/// </summary>
public sealed record ProxySettings
{
    public ProxyType Type { get; init; } = ProxyType.System;

    /// <summary>
    /// Gets a value that indicates whether the application authenticates to the proxy server as the current
    /// Windows user. If <see langword="false"/>, it uses the proxy credentials that the user stored, or the
    /// current Windows user if none are stored.
    /// </summary>
    public bool UseDefaultCredentials { get; init; } = true;

    /// <summary>
    /// Gets the address of the proxy server. It's used only when <see cref="Type"/> is
    /// <see cref="ProxyType.Custom"/>.
    /// </summary>
    public string? Address { get; init; }

    /// <summary>
    /// Gets a value that indicates whether requests to local addresses bypass the proxy server.
    /// </summary>
    public bool BypassOnLocal { get; init; } = true;

    /// <summary>
    /// Gets the addresses that bypass the proxy server, as regular expressions separated by semicolons, such as
    /// <c>.*\.contoso\.com;10\..*</c>.
    /// </summary>
    public string? BypassList { get; init; }

    /// <summary>
    /// Determines whether the specified text is a valid proxy server address.
    /// </summary>
    /// <remarks>
    /// An address without a scheme, such as <c>proxy.contoso.com:8080</c>, is treated as an HTTP proxy address.
    /// </remarks>
    public static bool IsValidAddress(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        var absolute = address.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal)
            ? address
            : $"{Uri.UriSchemeHttp}{Uri.SchemeDelimiter}{address}";

        return Uri.TryCreate(absolute, UriKind.Absolute, out _);
    }

    /// <summary>
    /// Returns the entries in the specified bypass list that aren't valid regular expressions.
    /// </summary>
    /// <remarks>
    /// Entries are separated by semicolons. Empty entries are ignored.
    /// </remarks>
    public static IReadOnlyList<string> GetInvalidBypassPatterns(string? bypassList)
    {
        var patterns = bypassList?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

        return [.. patterns.Where(pattern => !IsRegularExpression(pattern))];
    }

    private static bool IsRegularExpression(string pattern)
    {
        try
        {
            // WebProxy creates each bypass pattern with the same options.
            _ = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
