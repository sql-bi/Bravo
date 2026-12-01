using System;
using Bravo.Core.Browser;
using Bravo.Desktop.WebView;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

public sealed class WebViewFailureMessageTests
{
    // The download link of the Evergreen WebView2 Runtime installer, the same URL that 1.0.x offers in this case.
    [Fact]
    public void For_RuntimeMissing_OffersTheInstallerOfTheRuntime()
    {
        var message = WebViewFailureMessage.For(WebViewFailure.RuntimeMissing, error: null);

        Assert.Equal("https://go.microsoft.com/fwlink/p/?LinkId=2124703", message.LinkAddress);
    }

    // The dialog opens the URL with the browser launcher, which opens only URLs on trusted sites.
    [Fact]
    public void For_RuntimeMissing_OffersAnAddressOfATrustedSite()
    {
        var message = WebViewFailureMessage.For(WebViewFailure.RuntimeMissing, error: null);

        Assert.True(TrustedSites.Contains(new Uri(message.LinkAddress!)));
    }

    // The failure is passed by name: WebViewFailure is not public, and a public test method cannot have a parameter
    // of a non-public type.
    [Theory]
    [InlineData(nameof(WebViewFailure.ContentMissing))]
    [InlineData(nameof(WebViewFailure.StartFailed))]
    [InlineData(nameof(WebViewFailure.RenderProcessExited))]
    [InlineData(nameof(WebViewFailure.BrowserProcessExited))]
    public void For_AnyOtherFailureThatEndsTheApplication_HasATextAndNoAddress(string failure)
    {
        var message = WebViewFailureMessage.For(Enum.Parse<WebViewFailure>(failure), error: null);

        Assert.NotEmpty(message.Heading);
        Assert.NotEmpty(message.Text);
        Assert.Null(message.LinkAddress);
    }

    [Fact]
    public void For_StartFailed_TellsWhatTheEngineReported()
    {
        var error = new UnauthorizedAccessException("Access is denied.");

        var message = WebViewFailureMessage.For(WebViewFailure.StartFailed, error);

        Assert.Contains("System.UnauthorizedAccessException: Access is denied.", message.Text);
    }

    [Fact]
    public void For_FailureThatNeverEndsTheApplication_IsNotAMessage()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WebViewFailureMessage.For(WebViewFailure.Transient, error: null));
    }
}
