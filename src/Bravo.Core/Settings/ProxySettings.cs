using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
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
    /// The scheme must be one that .NET supports for a proxy: <c>http</c>, <c>https</c>, <c>socks4</c>,
    /// <c>socks4a</c>, or <c>socks5</c>.
    /// </remarks>
    public static bool IsValidAddress(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        return TryCreateAddressUri(address, out _);
    }

    /// <summary>
    /// Returns the entries in the specified bypass list that aren't valid regular expressions.
    /// </summary>
    /// <remarks>
    /// Entries are separated by semicolons. Empty entries are ignored.
    /// </remarks>
    public static IReadOnlyList<string> GetInvalidBypassPatterns(string? bypassList)
    {
        return [.. SplitBypassList(bypassList).Where(pattern => !IsRegularExpression(pattern))];
    }

    /// <summary>
    /// Returns <see cref="Address"/> as an absolute URI. An address without a scheme gets the <c>http</c>
    /// scheme.
    /// </summary>
    /// <returns>
    /// The URI, or <see langword="null"/> if <see cref="Address"/> is <see langword="null"/>, empty, white
    /// space, or not a valid address.
    /// </returns>
    public Uri? GetAddressUri()
    {
        return !string.IsNullOrWhiteSpace(Address) && TryCreateAddressUri(Address, out var uri) ? uri : null;
    }

    /// <summary>
    /// Returns the entries in <see cref="BypassList"/>, each of which is a regular expression pattern. Empty
    /// entries are ignored.
    /// </summary>
    public IReadOnlyList<string> GetBypassPatterns()
    {
        return SplitBypassList(BypassList);
    }

    private static bool TryCreateAddressUri(string address, [NotNullWhen(true)] out Uri? uri)
    {
        var absolute = address.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal)
            ? address
            : $"{Uri.UriSchemeHttp}{Uri.SchemeDelimiter}{address}";

        // With any other scheme, .NET fails every request that goes through the proxy.
        // https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/HttpUtilities.SocketsHttpHandler.cs#L24
        if (Uri.TryCreate(absolute, UriKind.Absolute, out uri)
            && uri.Scheme is "http" or "https" or "socks4" or "socks4a" or "socks5")
        {
            return true;
        }

        uri = null;
        return false;
    }

    private static string[] SplitBypassList(string? bypassList)
    {
        return bypassList?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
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
