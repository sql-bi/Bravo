using System;
using System.Threading;
using Bravo.Core.AnalysisServices;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.AnalysisServices;

/// <summary>
/// Tests the outcomes that need no engine. The database isn't connected, so the library refuses to save it.
/// </summary>
public sealed class DatabaseExtensionsTests
{
    private readonly Database _database = SampleVpaxFile.CreateDatabase();

    [Fact]
    public void Update_ReturnsErrorOfUpdateWithoutSaving()
    {
        var result = _database.Update<string>(
            _ => DesktopReportErrors.NotReady,
            DesktopReportErrors.UpdateFailed,
            TestContext.Current.CancellationToken);

        Assert.Equal(DesktopReportErrors.NotReady, result.Error);
    }

    [Fact]
    public void Update_ReturnsRefusal()
    {
        var result = _database.Update<string>(
            model => model.Name,
            DesktopReportErrors.UpdateFailed,
            TestContext.Current.CancellationToken);

        Assert.Equal("power-bi/desktop/update-failed", result.Error?.Code);
        Assert.IsType<InvalidOperationException>(result.Error?.Exception);
    }

    [Fact]
    public void Update_SavesNothingIfAlreadyCanceled()
    {
        Assert.Throws<OperationCanceledException>(
            () => _database.Update<string>(
                model => model.Name,
                DesktopReportErrors.UpdateFailed,
                new CancellationToken(canceled: true)));
    }
}
