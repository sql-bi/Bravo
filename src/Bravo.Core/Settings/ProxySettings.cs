using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bravo.Core.Settings;

public sealed record ProxySettings
{
    public ProxyType Type { get; init; } = ProxyType.System;

    /// <summary>
    /// <see langword="true"/> to authenticate to the proxy as the current Windows user; <see langword="false"/>
    /// to use the proxy credentials that the user stored.
    /// </summary>
    /// <remarks>
    /// If none are stored, the current Windows user is still used.
    /// </remarks>
    public bool UseDefaultCredentials { get; init; } = true;

    /// <summary>
    /// The address of the proxy server, used only when <see cref="Type"/> is <see cref="ProxyType.Custom"/>.
    /// </summary>
    public string? Address { get; init; }

    public bool BypassOnLocal { get; init; } = true;

    /// <summary>
    /// The addresses that bypass the proxy: regular expressions separated by semicolons, such as
    /// <c>.*\.contoso\.com;10\..*</c>.
    /// </summary>
    public string? BypassList { get; init; }

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="address"/> is a valid proxy address.
    /// </summary>
    /// <remarks>
    /// An address without a scheme, such as <c>proxy.contoso.com:8080</c>, is treated as the address of an HTTP
    /// proxy.
    /// </remarks>
    public static bool IsServerAddress(string address)
    {
        ArgumentNullException.ThrowIfNull(address);

        return TryCreateServerAddress(address, out _);
    }

    /// <summary>
    /// Returns the entries of <paramref name="bypassList"/> that are not valid regular expressions.
    /// </summary>
    /// <remarks>
    /// Entries are separated by semicolons, and empty entries are ignored.
    /// </remarks>
    public static IReadOnlyList<string> FindInvalidBypassPatterns(string? bypassList)
    {
        return [.. SplitPatterns(bypassList).Where(pattern => !IsRegularExpression(pattern))];
    }

    /// <summary>
    /// Returns <see cref="Address"/> as an absolute URI, or <see langword="null"/> if it is empty or not a
    /// valid address.
    /// </summary>
    /// <remarks>
    /// An address without a scheme gets the <c>http</c> scheme.
    /// </remarks>
    public Uri? GetServerAddress()
    {
        if (string.IsNullOrWhiteSpace(Address) || !TryCreateServerAddress(Address, out var address))
        {
            return null;
        }

        return address;
    }

    /// <summary>
    /// Returns the non-empty entries of <see cref="BypassList"/>, each a regular expression pattern.
    /// </summary>
    public IReadOnlyList<string> GetBypassPatterns()
    {
        return SplitPatterns(BypassList);
    }

    private static bool TryCreateServerAddress(string text, [NotNullWhen(true)] out Uri? address)
    {
        var absolute = text.Contains(Uri.SchemeDelimiter, StringComparison.Ordinal)
            ? text
            : $"{Uri.UriSchemeHttp}{Uri.SchemeDelimiter}{text}";

        return Uri.TryCreate(absolute, UriKind.Absolute, out address);
    }

    private static string[] SplitPatterns(string? bypassList)
    {
        return bypassList?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
    }

    private static bool IsRegularExpression(string pattern)
    {
        try
        {
            _ = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
