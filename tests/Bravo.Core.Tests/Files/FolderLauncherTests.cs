using System.IO;
using Bravo.Core.Files;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Files;

public sealed class FolderLauncherTests
{
    private readonly FolderLauncher _launcher = new();

    [Fact]
    public void Launch_ReturnsErrorIfFolderIsGone()
    {
        using var folder = new TemporaryFolder();

        var result = _launcher.Launch(Path.Combine(folder.Path, "Missing"));

        Assert.Equal("files/folder-not-found", result.Error?.Code);
    }

    [Fact]
    public void Launch_NeverOpensFile()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Export");
        File.WriteAllText(path, "");

        var result = _launcher.Launch(path);

        Assert.Equal("files/folder-not-found", result.Error?.Code);
    }
}
