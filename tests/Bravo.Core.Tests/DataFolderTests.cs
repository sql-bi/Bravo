using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests;

public sealed class DataFolderTests : IDisposable
{
    private const string Variable = "BRAVO_DATA_FOLDER";

    private readonly string? _originalValue = Environment.GetEnvironmentVariable(Variable);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, _originalValue);
    }

    [Fact]
    public void Default_IsSeparateFolderInDebugBuild()
    {
        Environment.SetEnvironmentVariable(Variable, null);

        var path = DataFolder.Default.GetPath("usersettings.json");

        var configuration = typeof(DataFolder).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!;
        var name = configuration.Configuration == "Debug" ? "Bravo.Development" : "Bravo";
        var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Assert.Equal(Path.Combine(localApplicationData, name, "usersettings.json"), path);
    }

    [Fact]
    public void ReadFile_WaitsForFileInUse()
    {
        using var folder = new TemporaryFolder();
        var dataFolder = new DataFolder(folder.Path);
        dataFolder.WriteFile("data.bin", [1]);
        var stream = new FileStream(dataFolder.GetPath("data.bin"), FileMode.Open, FileAccess.Read, FileShare.None);

        // The tests that run at the same time can keep the thread pool busy for longer than the reading waits.
        var closing = new Thread(() =>
        {
            Thread.Sleep(50);
            stream.Dispose();
        });
        closing.Start();

        Assert.Equal([1], dataFolder.ReadFile("data.bin"));
        closing.Join();
    }

    [Fact]
    public void ReadFile_ReturnsNullWithoutFile()
    {
        using var folder = new TemporaryFolder();

        Assert.Null(new DataFolder(folder.Path).ReadFile("data.bin"));
        Assert.Null(new DataFolder(Path.Combine(folder.Path, "Missing")).ReadFile("data.bin"));
    }

    [Fact]
    public void WriteFile_KeepsOnlyOldContentIfItFails()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux replaces a file that is open.");
        using var folder = new TemporaryFolder();
        var dataFolder = new DataFolder(folder.Path);
        dataFolder.WriteFile("data.bin", [1]);

        using (new FileStream(dataFolder.GetPath("data.bin"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<Exception>(() => dataFolder.WriteFile("data.bin", [2]));
        }

        Assert.Equal([1], dataFolder.ReadFile("data.bin"));
        Assert.Equal(["data.bin"], folder.GetFileNames());
    }

    [Fact]
    public void Default_IsFolderInEnvironmentVariable()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Bravo.Tests");
        Environment.SetEnvironmentVariable(Variable, folder);

        var path = DataFolder.Default.GetPath("usersettings.json");

        Assert.Equal(Path.Combine(folder, "usersettings.json"), path);
    }
}
