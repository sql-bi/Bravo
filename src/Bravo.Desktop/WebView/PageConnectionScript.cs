using System;
using System.Text.Json;

namespace Bravo.Desktop.WebView;

/// <summary>
/// The script that gives the web UI the base URL and the token of the API, as the object
/// <c>window.bravoHost</c> with the members <c>address</c> and <c>token</c>.
/// </summary>
/// <remarks>
/// <see cref="WebViewHost"/> registers it to run in every document before the scripts of the document, so the
/// object exists when the first script of the web UI runs.
/// </remarks>
internal static class PageConnectionScript
{
    // The web UI reads the object by this name (start in web/main.ts), and the development server defines the
    // same object for the web UI in a browser (web/dev-server.mjs). Change the name or a member in the three
    // places together.
    public const string ObjectName = "bravoHost";

    /// <summary>
    /// Creates the script.
    /// </summary>
    /// <remarks>
    /// It defines the object only in a document whose origin is <see cref="PageAddress.Origin"/>. The object is
    /// frozen and the property is neither writable nor configurable, so no script can replace the connection or
    /// change it.
    /// </remarks>
    public static string Create(Uri apiAddress, string token)
    {
        ArgumentNullException.ThrowIfNull(apiAddress);
        ArgumentException.ThrowIfNullOrEmpty(token);

        // JsonSerializer writes each value as a JSON string, which is also a JavaScript string literal. The
        // address has no trailing slash: the web UI appends the path of a route, which starts with a slash.
        var origin = JsonSerializer.Serialize(PageAddress.Origin);
        var name = JsonSerializer.Serialize(ObjectName);
        var address = JsonSerializer.Serialize(apiAddress.GetLeftPart(UriPartial.Authority));
        var tokenValue = JsonSerializer.Serialize(token);

        // WebView2 runs the script in every document, also in a frame: the origin check keeps the token out of a
        // document of another origin.
        return $$"""
            (() => {
                if (window.location.origin !== {{origin}}) {
                    return;
                }
                Object.defineProperty(window, {{name}}, {
                    value: Object.freeze({ address: {{address}}, token: {{tokenValue}} }),
                    writable: false,
                    configurable: false,
                    enumerable: false
                });
            })();
            """;
    }
}
