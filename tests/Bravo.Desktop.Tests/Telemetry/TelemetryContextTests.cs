using System;
using Bravo.Core.Updates;
using Bravo.Desktop.Telemetry;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

public sealed class TelemetryContextTests
{
    private static readonly TelemetrySession s_session = new("session-of-the-test");

    [Fact]
    public void Create_NamesTheUserAndTheComputerByTheirHashes()
    {
        var context = TelemetryContext.Create(BuildIdentity.Development("1.1.0"), s_session, Installation.None, null);

        Assert.Equal(TelemetryIdentity.UserId(Environment.MachineName, Environment.UserName), context.UserId);
        Assert.Equal(TelemetryIdentity.RoleInstance(Environment.MachineName), context.RoleInstance);
        Assert.Equal(s_session.Id, context.SessionId);
    }

    [Fact]
    public void Create_ReleaseBuild_HasThePropertiesOf10x()
    {
        var identity = BuildIdentity.Release("1.1.0") with { FileVersion = new Version(1, 1, 0, 7), IncludesRuntime = true };

        var context = TelemetryContext.Create(identity, s_session, Installation.PerUser, "131.0.2903.70");

        Assert.Equal("1.1.0", context.Version);
        Assert.Equal("Bravo", context.Properties["ProductName"]);
        Assert.Equal("1.1.0", context.Properties["Version"]);
        Assert.Equal("1.1.0.7", context.Properties["Build"]);
        Assert.Equal("SelfContained", context.Properties["PublishMode"]);
        Assert.Equal("PerUser", context.Properties["InstallScope"]);
        Assert.Equal("131.0.2903.70", context.Properties["WebView2Version"]);
    }

    [Fact]
    public void ForPage_GivesThePageTheValuesOfTheHost()
    {
        var context = TelemetryContext.Create(BuildIdentity.Development("1.1.0"), s_session, Installation.PerMachine, "131.0.2903.70");

        var page = context.ForPage("InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9");

        Assert.Equal("InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9", page.ConnectionString);
        Assert.Equal(context.UserId, page.UserId);
        Assert.Equal(s_session.Id, page.SessionId);
        Assert.Equal("1.1.0", page.Version);
        Assert.Equal(context.Properties, page.Properties);
    }

    [Theory]
    [InlineData(false, false, "FrameworkDependent")]
    [InlineData(false, true, "SelfContained")]
    [InlineData(true, true, "None")]
    public void Create_PublishMode_IsTheValueOf10x(bool isDevelopmentBuild, bool includesRuntime, string expected)
    {
        var build = isDevelopmentBuild ? BuildIdentity.Development("1.1.0") : BuildIdentity.Release("1.1.0");
        var identity = build with { IncludesRuntime = includesRuntime };

        var context = TelemetryContext.Create(identity, s_session, Installation.None, null);

        Assert.Equal(expected, context.Properties["PublishMode"]);
    }

    [Theory]
    [InlineData(Installation.None, "Portable")]
    [InlineData(Installation.PerUser, "PerUser")]
    [InlineData(Installation.PerMachine, "PerMachine")]
    public void Create_InstallScope_IsTheValueOf10x(Installation installation, string expected)
    {
        var context = TelemetryContext.Create(BuildIdentity.Development("1.1.0"), s_session, installation, null);

        Assert.Equal(expected, context.Properties["InstallScope"]);
    }

    [Fact]
    public void Create_WithoutTheRuntimeOfTheWebview_SendsAnEmptyVersion()
    {
        var context = TelemetryContext.Create(BuildIdentity.Development("1.1.0"), s_session, Installation.None, null);

        Assert.Equal(string.Empty, context.Properties["WebView2Version"]);
    }
}
