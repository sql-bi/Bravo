using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Bravo.Core.Settings;

namespace Bravo.Api.Options;

/// <summary>
/// The user's proxy options for the application's HTTP connections. A change to <c>type</c>, <c>address</c>,
/// <c>bypassOnLocal</c>, or <c>bypassList</c> takes effect the next time the application starts.
/// </summary>
public sealed record ProxyOptions : IValidatableObject
{
    /// <summary>
    /// The proxy that the application uses.
    /// </summary>
    public required ProxyType Type { get; init; }

    /// <summary>
    /// <see langword="true"/> to authenticate to the proxy server as the current Windows user.
    /// <see langword="false"/> to use the proxy credentials that the user stored with
    /// <c>POST /network/proxy-credentials/prompt</c>, or the current Windows user if none are stored.
    /// </summary>
    public required bool UseDefaultCredentials { get; init; }

    /// <summary>
    /// The address of the proxy server, such as <c>proxy.contoso.com:8080</c>. It's used only when <c>type</c> is
    /// <c>Custom</c>. The scheme can be <c>http</c>, <c>https</c>, <c>socks4</c>, <c>socks4a</c>, or
    /// <c>socks5</c>, and an address without a scheme is treated as an HTTP proxy address. If the member is
    /// omitted, empty, or white space, there's no address. Any other text that isn't a valid address is a
    /// validation error.
    /// </summary>
    public string? Address { get; init; }

    /// <summary>
    /// <see langword="true"/> to send requests to local addresses directly, bypassing the proxy server. It's used
    /// only when <c>type</c> is <c>Custom</c>.
    /// </summary>
    public required bool BypassOnLocal { get; init; }

    /// <summary>
    /// The addresses that bypass the proxy server, as regular expressions separated by semicolons, such as
    /// <c>.*\.contoso\.com;10\..*</c>. It's used only when <c>type</c> is <c>Custom</c>. If the member is omitted,
    /// empty, or white space, no address bypasses the proxy server. An entry that isn't a valid regular
    /// expression is a validation error.
    /// </summary>
    public string? BypassList { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var address = NullIfWhiteSpace(Address);
        if (address is not null && !ProxySettings.IsValidAddress(address))
        {
            yield return new ValidationResult("The value is not a valid proxy server address.", [nameof(Address)]);
        }

        foreach (var pattern in ProxySettings.GetInvalidBypassPatterns(BypassList))
        {
            yield return new ValidationResult($"'{pattern}' is not a valid regular expression.", [nameof(BypassList)]);
        }
    }

    internal static ProxyOptions FromSettings(ProxySettings settings)
    {
        return new ProxyOptions
        {
            Type = settings.Type,
            UseDefaultCredentials = settings.UseDefaultCredentials,
            Address = settings.Address,
            BypassOnLocal = settings.BypassOnLocal,
            BypassList = settings.BypassList,
        };
    }

    internal ProxySettings ToSettings()
    {
        return new ProxySettings
        {
            Type = Type,
            UseDefaultCredentials = UseDefaultCredentials,
            Address = NullIfWhiteSpace(Address),
            BypassOnLocal = BypassOnLocal,
            BypassList = NullIfWhiteSpace(BypassList),
        };
    }

    private static string? NullIfWhiteSpace(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
