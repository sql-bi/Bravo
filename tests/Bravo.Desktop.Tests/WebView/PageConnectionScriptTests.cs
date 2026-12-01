using System;
using Bravo.Desktop.WebView;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// Tests the text of the script. The behavior of the script in a document is tested with the real WebView2.
/// </summary>
public sealed class PageConnectionScriptTests
{
    private static readonly Uri s_apiAddress = new("http://127.0.0.1:50123/");

    [Fact]
    public void Create_AddressOfTheApi_IsWrittenWithoutASlashAtItsEnd()
    {
        var script = PageConnectionScript.Create(s_apiAddress, "token");

        Assert.Contains("address: \"http://127.0.0.1:50123\",", script);
    }

    [Fact]
    public void Create_Script_DefinesTheObjectOnlyInADocumentOfTheOriginOfThePage()
    {
        var script = PageConnectionScript.Create(s_apiAddress, "token");

        Assert.Contains("if (window.location.origin !== \"https://bravo.invalid\")", script);
        Assert.Contains("Object.defineProperty(window, \"bravoHost\"", script);
    }

    // A token consists of letters, digits, hyphens and underscores. The script must remain a single script whatever
    // value it is given.
    [Fact]
    public void Create_TextThatWouldEndTheLiteral_IsEscaped()
    {
        var script = PageConnectionScript.Create(s_apiAddress, "\"}); alert('x'); ({\"</script>");

        Assert.DoesNotContain("alert('x')", script);
        Assert.DoesNotContain("</script>", script);
    }
}
