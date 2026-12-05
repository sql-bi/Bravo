using System;
using Bravo.Core.Hosting;
using Bravo.Core.Telemetry;
using Xunit;

namespace Bravo.Core.Tests.Telemetry;

public sealed class TelemetryCommonPropertiesTests
{
    private static readonly TelemetrySession s_session = new("session-of-the-test");

    [Fact]
    public void Create_AnyBuild_HashesTheUserNameAndTheComputerName()
    {
        var properties = TelemetryCommonProperties.Create(CreateEnvironment(), s_session, InstallationContext.None, null);

        Assert.Equal(TelemetryIdentity.GetUserId(Environment.MachineName, Environment.UserName), properties.UserId);
        Assert.Equal(TelemetryIdentity.GetRoleInstance(Environment.MachineName), properties.RoleInstance);
        Assert.Equal(s_session.Id, properties.SessionId);
        Assert.Equal(Environment.OSVersion.ToString(), properties.OperatingSystem);
    }

    // Queries on the Application Insights resource read these names and values in the items of every released
    // version.
    [Fact]
    public void Create_ReleaseBuild_HasThePropertyNamesAndValuesThatEveryReleaseSends()
    {
        var environment = CreateEnvironment("Production", isSelfContained: true);

        var properties = TelemetryCommonProperties.Create(environment, s_session, InstallationContext.PerUser, "131.0.2903.70");

        Assert.Equal("1.1.0", properties.ApplicationVersion);
        Assert.Equal(6, properties.Properties.Count);
        Assert.Equal("Bravo", properties.Properties["ProductName"]);
        Assert.Equal("1.1.0", properties.Properties["Version"]);
        Assert.Equal("1.1.0.7", properties.Properties["Build"]);
        Assert.Equal("SelfContained", properties.Properties["PublishMode"]);
        Assert.Equal("PerUser", properties.Properties["InstallScope"]);
        Assert.Equal("131.0.2903.70", properties.Properties["WebView2Version"]);
    }

    [Theory]
    [InlineData("Production", false, "FrameworkDependent")]
    [InlineData("Production", true, "SelfContained")]
    [InlineData("Development", true, "None")]
    public void Create_PublishMode_IsFrameworkDependentSelfContainedOrNone(
        string environmentName,
        bool isSelfContained,
        string expected)
    {
        var environment = CreateEnvironment(environmentName, isSelfContained);

        var properties = TelemetryCommonProperties.Create(environment, s_session, InstallationContext.None, null);

        Assert.Equal(expected, properties.Properties["PublishMode"]);
    }

    [Theory]
    [InlineData(InstallationContext.None, "Portable")]
    [InlineData(InstallationContext.PerUser, "PerUser")]
    [InlineData(InstallationContext.PerMachine, "PerMachine")]
    public void Create_InstallScope_IsPortablePerUserOrPerMachine(InstallationContext installationContext, string expected)
    {
        var properties = TelemetryCommonProperties.Create(CreateEnvironment(), s_session, installationContext, null);

        Assert.Equal(expected, properties.Properties["InstallScope"]);
    }

    [Fact]
    public void Create_NoWebView2Runtime_HasAnEmptyWebView2Version()
    {
        var properties = TelemetryCommonProperties.Create(CreateEnvironment(), s_session, InstallationContext.None, null);

        Assert.Equal(string.Empty, properties.Properties["WebView2Version"]);
    }

    private static BravoHostEnvironment CreateEnvironment(string environmentName = "Development", bool isSelfContained = false)
    {
        return new BravoHostEnvironment
        {
            EnvironmentName = environmentName,
            ApplicationVersion = "1.1.0",
            FileVersion = new Version(1, 1, 0, 7),
            IsSelfContained = isSelfContained,
            ContentRootPath = @"C:\Program Files\Bravo",
            AppDataDirectory = @"C:\Tests\data",
        };
    }
}
