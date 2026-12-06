using System;
using Bravo.Desktop.WebView;
using Microsoft.Web.WebView2.Core;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

public sealed class WebViewManagerPermissionTests
{
    private const string AppDocument = "https://bravo.invalid/";

    // A value that the SDK's CoreWebView2PermissionKind enum doesn't define, as a later WebView2 Runtime
    // can send.
    private const CoreWebView2PermissionKind UndefinedKind = (CoreWebView2PermissionKind)999;

    /// <summary>
    /// Gets every permission kind that the referenced version of the WebView2 SDK defines.
    /// </summary>
    public static TheoryData<CoreWebView2PermissionKind> DefinedKinds => [.. Enum.GetValues<CoreWebView2PermissionKind>()];

    [Theory]
    [InlineData(CoreWebView2PermissionKind.ClipboardRead, "https://example.com/")]
    [InlineData(CoreWebView2PermissionKind.Camera, "https://example.com/")]
    [InlineData(UndefinedKind, "https://example.com/")]
    [InlineData(CoreWebView2PermissionKind.ClipboardRead, "http://bravo.invalid/")]
    [InlineData(CoreWebView2PermissionKind.ClipboardRead, "about:blank")]
    [InlineData(UndefinedKind, null)]
    public void GetPermissionState_RequestFromAnotherOrigin_ReturnsDeny(CoreWebView2PermissionKind kind, string? url)
    {
        var state = WebViewManager.GetPermissionState(kind, url);

        Assert.Equal(CoreWebView2PermissionState.Deny, state);
    }

    [Fact]
    public void GetPermissionState_ClipboardReadFromTheAppOrigin_ReturnsAllow()
    {
        var state = WebViewManager.GetPermissionState(CoreWebView2PermissionKind.ClipboardRead, AppDocument);

        Assert.Equal(CoreWebView2PermissionState.Allow, state);
    }

    // The kinds are listed here as they are in the method. The denied kinds aren't derived from the SDK enum.
    [Theory]
    [InlineData(CoreWebView2PermissionKind.UnknownPermission)]
    [InlineData(CoreWebView2PermissionKind.Microphone)]
    [InlineData(CoreWebView2PermissionKind.Camera)]
    [InlineData(CoreWebView2PermissionKind.Geolocation)]
    [InlineData(CoreWebView2PermissionKind.Notifications)]
    [InlineData(CoreWebView2PermissionKind.OtherSensors)]
    [InlineData(CoreWebView2PermissionKind.MultipleAutomaticDownloads)]
    [InlineData(CoreWebView2PermissionKind.FileReadWrite)]
    [InlineData(CoreWebView2PermissionKind.Autoplay)]
    [InlineData(CoreWebView2PermissionKind.LocalFonts)]
    [InlineData(CoreWebView2PermissionKind.MidiSystemExclusiveMessages)]
    [InlineData(CoreWebView2PermissionKind.WindowManagement)]
    [InlineData(CoreWebView2PermissionKind.PersistentStorage)]
    public void GetPermissionState_KindThatTheWebUIDoesNotUse_ReturnsDeny(CoreWebView2PermissionKind kind)
    {
        var state = WebViewManager.GetPermissionState(kind, AppDocument);

        Assert.Equal(CoreWebView2PermissionState.Deny, state);
    }

    // WebView2 then prompts the user. A decision that this application version made could break the web
    // UI after the WebView2 Runtime is updated.
    [Fact]
    public void GetPermissionState_KindThatTheSdkDoesNotDefine_ReturnsNull()
    {
        var state = WebViewManager.GetPermissionState(UndefinedKind, AppDocument);

        Assert.Null(state);
    }

    // Fails when a WebView2 package update defines a kind that the method doesn't list. Until someone
    // decides, that kind is left to WebView2, which might not be what the application wants.
    [Theory]
    [MemberData(nameof(DefinedKinds))]
    public void GetPermissionState_EveryKindThatTheSdkDefines_HasAState(CoreWebView2PermissionKind kind)
    {
        var state = WebViewManager.GetPermissionState(kind, AppDocument);

        Assert.True(
            state is not null,
            $"The WebView2 SDK defines the permission kind {kind}, and WebViewManager.GetPermissionState has no "
            + "state for it. Decide the state for the web UI, and add the kind to the method with a comment that "
            + "says why.");
    }
}
