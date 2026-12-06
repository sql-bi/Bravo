using System;
using Bravo.Desktop.WebView;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// Tests the text of the connection script. <see cref="WebViewManagerTests"/> tests what the script does in a
/// document, with the real WebView2.
/// </summary>
public sealed class WebViewManagerConnectionScriptTests
{
    private static readonly Uri s_apiAddress = new("http://127.0.0.1:50123/");

    [Fact]
    public void CreateConnectionScript_ApiAddress_HasNoTrailingSlash()
    {
        var script = WebViewManager.CreateConnectionScript(s_apiAddress, "token");

        Assert.Contains("address: \"http://127.0.0.1:50123\",", script, StringComparison.Ordinal);
    }

    [Fact]
    public void CreateConnectionScript_AnyValues_DefinesTheObjectOnlyInTheAppOrigin()
    {
        var script = WebViewManager.CreateConnectionScript(s_apiAddress, "token");

        Assert.Contains("if (window.location.origin !== \"https://bravo.invalid\")", script, StringComparison.Ordinal);
        Assert.Contains("Object.defineProperty(window, \"bravoHost\"", script, StringComparison.Ordinal);
    }

    // A token consists of letters, digits, hyphens, and underscores. The script must remain a single script
    // whatever value it's given.
    [Fact]
    public void CreateConnectionScript_TokenThatWouldEndTheStringLiteral_IsEscaped()
    {
        var script = WebViewManager.CreateConnectionScript(s_apiAddress, "\"}); alert('x'); ({\"</script>");

        Assert.DoesNotContain("alert('x')", script, StringComparison.Ordinal);
        Assert.DoesNotContain("</script>", script, StringComparison.Ordinal);
    }
}
