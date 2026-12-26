using System;

namespace Bravo.WebView;

internal static class UriExtensions
{
    /// <summary>
    /// Determines whether this address is a base of another one, which is a string because WebView2 reports addresses
    /// that way. Returns <see langword="false"/> if the string isn't an absolute address.
    /// </summary>
    public static bool IsBaseOf(this Uri uri, string address)
    {
        return Uri.TryCreate(address, UriKind.Absolute, out var other) && uri.IsBaseOf(other);
    }
}
