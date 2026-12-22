using System;
using Bravo.WebView;
using Xunit;

namespace Bravo.Tests.WebView;

public sealed class UriExtensionsTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5000/", true)]
    [InlineData("http://127.0.0.1:5000/index.html?a=b#c", true)]
    [InlineData("https://127.0.0.1:5000/", false)]
    [InlineData("http://127.0.0.1:5001/", false)]
    [InlineData("http://localhost:5000/", false)]
    [InlineData("http://127.0.0.1:5000@example.com/", false)]
    [InlineData("about:blank", false)]
    [InlineData("mailto:someone@example.com", false)]
    [InlineData("/index.html", false)]
    [InlineData("", false)]
    public void IsBaseOf_AcceptsOnlyAddressesOfSameOrigin(string address, bool expected)
    {
        var pageAddress = new Uri("http://127.0.0.1:5000/#key=abc");

        Assert.Equal(expected, pageAddress.IsBaseOf(address));
    }
}
