using System;
using Bravo.Core.PowerBI.Desktop;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Desktop;

public sealed class DesktopReportTests
{
    private const int Port = 50000;
    private const string Server = "localhost:50000";

    [Theory]
    [InlineData("Sales", "Sales")]
    [InlineData("Untitled - Power BI Desktop", "Untitled")]
    [InlineData("", Server)]
    public void Create_ReturnsReportWithOneDatabase(string title, string name)
    {
        var report = DesktopReport.Create(new DesktopInstance(Port, title), new[] { "Model" });

        Assert.NotNull(report);
        Assert.Equal(name, report.Name);
        Assert.Equal(Server, report.Server);
        Assert.Equal("Model", report.Database.Value);
    }

    [Fact]
    public void Create_ReturnsLiveConnectionWithoutDatabase()
    {
        var report = DesktopReport.Create(new DesktopInstance(Port, "Sales"), Array.Empty<string>());

        Assert.NotNull(report);
        Assert.Equal("Sales", report.Name);
        Assert.Equal(DesktopReportError.LiveConnection, report.Database.Error?.Error);
    }

    [Fact]
    public void Create_ReturnsFailedConnection()
    {
        var error = DesktopReportException.ConnectionFailed(Server, new TimeoutException());

        var report = DesktopReport.Create(new DesktopInstance(Port, "Sales"), error);

        Assert.NotNull(report);
        Assert.Same(error, report.Database.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Untitled - Power BI Desktop")]
    public void Create_ReturnsNullWhileReportIsLoading(string title)
    {
        var instance = new DesktopInstance(Port, title);
        var error = DesktopReportException.ConnectionFailed(Server, new TimeoutException());

        Assert.Null(DesktopReport.Create(instance, Array.Empty<string>()));
        Assert.Null(DesktopReport.Create(instance, error));
    }

    [Fact]
    public void Create_ReturnsNullWhileModelIsReplaced()
    {
        var instance = new DesktopInstance(Port, "Sales");

        var report = DesktopReport.Create(instance, new[] { "Old model", "New model" });

        Assert.Null(report);
    }
}
