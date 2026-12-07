using System;
using Bravo.Core.Hosting;
using Bravo.Core.Updates;
using Xunit;

namespace Bravo.Core.Tests.Updates;

public sealed class ProductReleaseTests
{
    private const string Folder = "https://github.com/sql-bi/Bravo/releases/download/v1.1.0/";

    [Fact]
    public void TryParse_FeedWithUnknownMembers_ReadsTheRelease()
    {
        var json = """
            {
              "channel": "Stable",
              "version": "1.1.0.188",
              "download": "https://github.com/sql-bi/Bravo/releases/download/v1.1.0/Bravo.1.1.0.x64.msi",
              "changelog": "https://github.com/sql-bi/Bravo/releases/tag/v1.1.0",
              "notes": ["a member that a later release adds"]
            }
            """;

        var parsed = ProductRelease.TryParse(json, out var release);

        Assert.True(parsed);
        Assert.Equal(new Version(1, 1, 0, 188), release!.Version);
        Assert.Equal(new Uri($"{Folder}Bravo.1.1.0.x64.msi"), release.DownloadAddress);
        Assert.Equal(new Uri("https://github.com/sql-bi/Bravo/releases/tag/v1.1.0"), release.ReleaseNotesAddress);
    }

    // The web UI opens both URLs in the default browser, which opens only a page on a trusted site.
    [Theory]
    [InlineData("")]
    [InlineData("<html>Sign in to the proxy server</html>")]
    [InlineData("[]")]
    [InlineData("""{ "download": "https://github.com/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": "1.1", "download": "https://github.com/a.msi" }""")]
    [InlineData("""{ "version": "soon", "download": "https://github.com/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": 1.1, "download": "https://github.com/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": "\ud800", "download": "https://github.com/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": "1.1.0.188", "download": "/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": "1.1.0.188", "download": "file:///C:/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": "1.1.0.188", "download": "https://attacker.test/a.msi", "changelog": "https://github.com/" }""")]
    [InlineData("""{ "version": "1.1.0.188", "download": "https://github.com/a.msi", "changelog": "http://127.0.0.1/" }""")]
    [InlineData("""{ "version": "1.1.0.188", "download": "https://github.com/a.msi", "changelog": null }""")]
    public void TryParse_TextIsNotAValidFeed_ReturnsFalse(string text)
    {
        var parsed = ProductRelease.TryParse(text, out var release);

        Assert.False(parsed);
        Assert.Null(release);
    }

    // Every installed version requests the file for its own kind of copy under one of these six names, so a
    // release must publish all six.
    [Theory]
    [InlineData(InstallationContext.PerMachine, true, "Bravo.1.1.0.x64.msi")]
    [InlineData(InstallationContext.PerUser, true, "Bravo.1.1.0.x64-userinstaller.msi")]
    [InlineData(InstallationContext.None, true, "Bravo.1.1.0.x64-portable.zip")]
    [InlineData(InstallationContext.PerMachine, false, "Bravo.1.1.0.x64-frameworkdependent.msi")]
    [InlineData(InstallationContext.PerUser, false, "Bravo.1.1.0.x64-frameworkdependent-userinstaller.msi")]
    [InlineData(InstallationContext.None, false, "Bravo.1.1.0.x64-frameworkdependent-portable.zip")]
    public void GetFileAddress_KindOfCopy_IsTheFileOfThatKindInTheSameFolder(
        InstallationContext installationContext,
        bool isSelfContained,
        string fileName)
    {
        var release = CreateRelease(new Uri($"{Folder}Bravo.1.1.0.x64.msi"));

        var address = release.GetFileAddress(installationContext, isSelfContained);

        Assert.Equal(new Uri($"{Folder}{fileName}"), address);
    }

    [Fact]
    public void GetFileAddress_DownloadAddressHasAQuery_KeepsTheQuery()
    {
        var release = CreateRelease(new Uri("https://downloads.bravo.test/releases/Bravo.1.1.0.x64.msi?source=feed"));

        var address = release.GetFileAddress(InstallationContext.PerUser, isSelfContained: true);

        Assert.Equal("https://downloads.bravo.test/releases/Bravo.1.1.0.x64-userinstaller.msi?source=feed", address.AbsoluteUri);
    }

    private static ProductRelease CreateRelease(Uri downloadAddress)
    {
        return new ProductRelease
        {
            Version = new Version(1, 1, 0, 188),
            DownloadAddress = downloadAddress,
            ReleaseNotesAddress = new Uri("https://github.com/sql-bi/Bravo/releases/tag/v1.1.0"),
        };
    }
}
