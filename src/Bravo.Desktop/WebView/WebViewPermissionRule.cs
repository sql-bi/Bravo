using Microsoft.Web.WebView2.Core;

namespace Bravo.Desktop.WebView;

/// <summary>
/// Answers the permission requests of WebView2. <see cref="Decide"/> names every
/// <see cref="CoreWebView2PermissionKind"/> that it answers, so an update of the WebView2 SDK cannot change an
/// answer. When an update adds a kind,
/// <c>WebViewPermissionRuleTests.Decide_EveryKindThatTheSdkNames_HasAnAnswerOfTheRule</c> fails until the kind
/// is added here.
/// </summary>
internal static class WebViewPermissionRule
{
    /// <summary>
    /// Returns the answer to a request of <paramref name="kind"/> from the document at
    /// <paramref name="address"/>, or <see langword="null"/> to leave the request unanswered: WebView2 then
    /// applies its default behavior, which normally prompts the user.
    /// </summary>
    public static CoreWebView2PermissionState? Decide(CoreWebView2PermissionKind kind, string? address)
    {
        if (!PageAddress.Contains(address))
        {
            return CoreWebView2PermissionState.Deny;
        }

        return kind switch
        {
            // The context menu of the web UI reads the clipboard for its Paste command
            // (web/helpers/contextmenu.ts).
            CoreWebView2PermissionKind.ClipboardRead => CoreWebView2PermissionState.Allow,

            // The known kinds that the web UI does not use.
            CoreWebView2PermissionKind.UnknownPermission
                or CoreWebView2PermissionKind.Microphone
                or CoreWebView2PermissionKind.Camera
                or CoreWebView2PermissionKind.Geolocation
                or CoreWebView2PermissionKind.Notifications
                or CoreWebView2PermissionKind.OtherSensors
                or CoreWebView2PermissionKind.MultipleAutomaticDownloads
                or CoreWebView2PermissionKind.FileReadWrite
                or CoreWebView2PermissionKind.Autoplay
                or CoreWebView2PermissionKind.LocalFonts
                or CoreWebView2PermissionKind.MidiSystemExclusiveMessages
                or CoreWebView2PermissionKind.WindowManagement
                or CoreWebView2PermissionKind.PersistentStorage => CoreWebView2PermissionState.Deny,

            // A kind that a later WebView2 SDK or WebView2 Runtime adds. It is left unanswered, not denied: a
            // later runtime could require a new permission for something that the web UI already does, and a
            // denial would then break the web UI with no way for the user to allow it.
            _ => null,
        };
    }
}
