using System.IO;
using Bravo.Core.Files;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Files;

public sealed class FileLauncherTests
{
    private readonly FileLauncher _launcher = new();

    [Fact]
    public void LaunchFile_ReturnsErrorIfFileIsGone()
    {
        using var folder = new TemporaryFolder();

        var result = _launcher.LaunchFile(Path.Combine(folder.Path, "Missing.xlsx"));

        Assert.Equal("files/file-not-found", result.Error?.Code);
    }

    [Fact]
    public void LaunchFile_NeverOpensFolder()
    {
        using var folder = new TemporaryFolder();

        var result = _launcher.LaunchFile(folder.Path);

        Assert.Equal("files/file-not-found", result.Error?.Code);
    }

    [Fact]
    public void LaunchFolder_ReturnsErrorIfFolderIsGone()
    {
        using var folder = new TemporaryFolder();

        var result = _launcher.LaunchFolder(Path.Combine(folder.Path, "Missing"));

        Assert.Equal("files/folder-not-found", result.Error?.Code);
    }

    [Fact]
    public void LaunchFolder_NeverOpensFile()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Combine(folder.Path, "Export");
        File.WriteAllText(path, "");

        var result = _launcher.LaunchFolder(path);

        Assert.Equal("files/folder-not-found", result.Error?.Code);
    }
}
