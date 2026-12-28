using System;
using System.IO;
using Bravo.Core.Files;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Files;

public sealed class TemporaryFileTests
{
    [Fact]
    public void MoveTo_GivesFileItsFinalName()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Sales.csv");

        using (var file = TemporaryFile.Create(folder.Path))
        {
            file.Content.WriteByte(1);
            Assert.StartsWith("Bravo-", Path.GetFileName(Assert.Single(Directory.GetFiles(folder.Path))));
            file.MoveTo(path, overwrite: false);
        }

        Assert.Equal([path], Directory.GetFiles(folder.Path));
        Assert.Equal([1], File.ReadAllBytes(path));
    }

    [Fact]
    public void MoveTo_NeverReplacesFileUnlessAsked()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Sales.csv");
        File.WriteAllText(path, "Another file");

        using (var file = TemporaryFile.Create(folder.Path))
        {
            Assert.ThrowsAny<IOException>(() => file.MoveTo(path, overwrite: false));
        }

        Assert.Equal([path], Directory.GetFiles(folder.Path));
        Assert.Equal("Another file", File.ReadAllText(path));
    }

    [Fact]
    public void Content_IsClosedToOtherPrograms()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux doesn't lock an open file.");
        using var folder = new TemporaryFolder();
        using var file = TemporaryFile.Create(folder.Path);
        var path = Assert.Single(Directory.GetFiles(folder.Path));

        Assert.ThrowsAny<IOException>(() => File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
    }

    [Fact]
    public void Dispose_DeletesIncompleteFile()
    {
        using var folder = new TemporaryFolder();

        TemporaryFile.Create(folder.Path).Dispose();

        Assert.Empty(Directory.GetFiles(folder.Path));
    }
}
