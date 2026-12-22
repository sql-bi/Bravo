using System;

namespace Bravo.WebView;

internal static class UriExtensions
{
    /// <summary>
    /// Makes the same check as <see cref="Uri.IsBaseOf(Uri)"/> on an address in a string, which is how WebView2 reports
    /// addresses. Returns <see langword="false"/> if the string isn't an absolute address.
    /// </summary>
    public static bool IsBaseOf(this Uri uri, string address)
    {
        return Uri.TryCreate(address, UriKind.Absolute, out var other) && uri.IsBaseOf(other);
    }
}
