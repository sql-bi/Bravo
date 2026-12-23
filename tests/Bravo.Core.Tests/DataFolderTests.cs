using System;
using System.IO;
using System.Reflection;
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
    public void Default_IsFolderInEnvironmentVariable()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Bravo.Tests");
        Environment.SetEnvironmentVariable(Variable, folder);

        var path = DataFolder.Default.GetPath("usersettings.json");

        Assert.Equal(Path.Combine(folder, "usersettings.json"), path);
    }
}
