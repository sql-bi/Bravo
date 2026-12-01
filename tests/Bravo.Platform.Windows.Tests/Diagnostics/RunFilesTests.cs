using System;
using System.IO;
using System.Linq;
using Bravo.Platform.Windows.Diagnostics;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Diagnostics;

public sealed class RunFilesTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public void GetName_Start_NamesTheRunByItsStartInUtcAndItsProcess()
    {
        var start = new DateTimeOffset(2026, 11, 22, 10, 30, 15, TimeSpan.FromHours(1));

        Assert.Equal("Bravo-20261122-093015-42.crash.json", RunFiles.GetName(start, processId: 42, ".crash.json"));
    }

    // Crash reports and log files share a folder, and each kind has its own limit on the number of files.
    [Fact]
    public void MakeRoom_FilesOfAnotherKind_AreNeitherDeletedNorCounted()
    {
        string[] names =
        [
            "Bravo-20261121-010000-1.log",
            "Bravo-20261121-010000-1.crash.json",
            "Bravo-20261121-020000-1.log",
            "Bravo-20261121-030000-1.log",
        ];
        foreach (var name in names)
        {
            File.WriteAllText(_folder.Combine(name), "An earlier run.");
        }

        RunFiles.MakeRoom(_folder.Path, ".log", maxFiles: 3);

        var kept = Directory.GetFiles(_folder.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["Bravo-20261121-010000-1.crash.json", "Bravo-20261121-020000-1.log", "Bravo-20261121-030000-1.log"],
            kept);
    }

    // On the first run, or on a crash before the log file was opened, the folder does not exist yet.
    [Fact]
    public void MakeRoom_FolderThatIsNotThere_CreatesIt()
    {
        var folder = _folder.Combine("Logs");

        RunFiles.MakeRoom(folder, ".crash.json", maxFiles: 10);

        Assert.True(Directory.Exists(folder));
    }
}
