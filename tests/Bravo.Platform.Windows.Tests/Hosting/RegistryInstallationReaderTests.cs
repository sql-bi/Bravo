using System;
using System.IO;
using Bravo.Core.Hosting;
using Bravo.Platform.Windows.Hosting;
using Xunit;

namespace Bravo.Platform.Windows.Tests.Hosting;

public sealed class RegistryInstallationReaderTests
{
    private const string ApplicationDirectory = @"C:\Program Files\Bravo\";

    [Theory]
    [InlineData(@"C:\Program Files\Bravo\")]
    [InlineData(@"C:\Program Files\Bravo")]
    [InlineData(@"c:\program files\bravo\")]
    [InlineData(@" C:\Program Files\Bravo\ ")]
    public void GetContext_MachineValueIsTheApplicationDirectory_IsPerMachine(string machineDirectory)
    {
        var context = RegistryInstallationReader.GetContext(machineDirectory, null, ApplicationDirectory);

        Assert.Equal(InstallationContext.PerMachine, context);
    }

    [Fact]
    public void GetContext_UserValueIsTheApplicationDirectory_IsPerUser()
    {
        var userDirectory = @"C:\Users\Someone\AppData\Local\Programs\Bravo\";

        var context = RegistryInstallationReader.GetContext(@"C:\Program Files\Bravo\", userDirectory, userDirectory);

        Assert.Equal(InstallationContext.PerUser, context);
    }

    // Both packages can be installed at the same time.
    [Fact]
    public void GetContext_BothValuesAreTheApplicationDirectory_IsPerMachine()
    {
        var context = RegistryInstallationReader.GetContext(ApplicationDirectory, ApplicationDirectory, ApplicationDirectory);

        Assert.Equal(InstallationContext.PerMachine, context);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", " ")]
    [InlineData(@"C:\Program Files\Bravo\Other\", @"C:\Users\Someone\AppData\Local\Programs\Bravo\")]
    [InlineData("C:\\Program Files\\Bra\0vo\\", null)]
    public void GetContext_NoValueIsTheApplicationDirectory_IsNone(string? machineDirectory, string? userDirectory)
    {
        var context = RegistryInstallationReader.GetContext(machineDirectory, userDirectory, ApplicationDirectory);

        Assert.Equal(InstallationContext.None, context);
    }

    // This test reads the machine registry and writes nothing. No package is ever installed in a newly
    // created temporary directory.
    [Fact]
    public void ReadContext_DirectoryThatNoPackageInstalled_IsNone()
    {
        var reader = new RegistryInstallationReader(CreateEnvironmentThatNoPackageInstalled());

        Assert.Equal(InstallationContext.None, reader.ReadContext());
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("2", true)]
    [InlineData("-1", true)]
    [InlineData(" 1 ", true)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData("yes", false)]
    [InlineData("true", false)]
    public void ParseTelemetryEnabled_RecordedValue_IsEnabledOnlyForANonZeroInteger(string value, bool enabled)
    {
        Assert.Equal(enabled, RegistryInstallationReader.ParseTelemetryEnabled(value));
    }

    [Fact]
    public void ReadTelemetryEnabled_DirectoryThatNoPackageInstalled_IsNull()
    {
        var reader = new RegistryInstallationReader(CreateEnvironmentThatNoPackageInstalled());

        Assert.Null(reader.ReadTelemetryEnabled());
    }

    private static BravoHostEnvironment CreateEnvironmentThatNoPackageInstalled()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        return new BravoHostEnvironment
        {
            EnvironmentName = "Development",
            ApplicationVersion = "1.1.0",
            ContentRootPath = directory,
            AppDataDirectory = directory,
        };
    }
}
