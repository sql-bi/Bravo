using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Bravo.Core.Settings;

namespace Bravo.Api.Options;

/// <summary>
/// The proxy options of the user, for the HTTP connections of the application. A change of <c>type</c>,
/// <c>address</c>, <c>bypassOnLocal</c> or <c>bypassList</c> takes effect at the next start of the application.
/// </summary>
public sealed record ProxyOptions : IValidatableObject
{
    /// <summary>
    /// Which proxy the application uses.
    /// </summary>
    public required ProxyType Type { get; init; }

    /// <summary>
    /// <see langword="true"/> to authenticate to the proxy server as the current Windows user.
    /// <see langword="false"/> to use the proxy credentials that the user stored with
    /// <c>POST /network/proxy-credentials/prompt</c>; if none are stored, the current Windows user is still used.
    /// </summary>
    public required bool UseDefaultCredentials { get; init; }

    /// <summary>
    /// The address of the proxy server, used only when <c>type</c> is <c>Custom</c>, such as
    /// <c>proxy.contoso.com:8080</c>. An address without a scheme is an HTTP proxy. Absent, empty or blank means
    /// no address. Any other text that is not a valid address is a validation error.
    /// </summary>
    public string? Address { get; init; }

    /// <summary>
    /// <see langword="true"/> to send the requests to local addresses directly, without the proxy server. Used
    /// only when <c>type</c> is <c>Custom</c>.
    /// </summary>
    public required bool BypassOnLocal { get; init; }

    /// <summary>
    /// The addresses that bypass the proxy server, used only when <c>type</c> is <c>Custom</c>: regular
    /// expressions separated by semicolons, such as <c>.*\.contoso\.com;10\..*</c>. Absent, empty or blank means
    /// none. An entry that is not a valid regular expression is a validation error.
    /// </summary>
    public string? BypassList { get; init; }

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
            Address = NullIfBlank(Address),
            BypassOnLocal = BypassOnLocal,
            BypassList = NullIfBlank(BypassList),
        };
    }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var address = NullIfBlank(Address);
        if (address is not null && !ProxySettings.IsServerAddress(address))
        {
            yield return new ValidationResult("The address is not the address of a server.", [nameof(Address)]);
        }

        foreach (var pattern in ProxySettings.FindInvalidBypassPatterns(BypassList))
        {
            var message = $"'{pattern}' is not a regular expression.";
            yield return new ValidationResult(message, [nameof(BypassList)]);
        }
    }

    private static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
