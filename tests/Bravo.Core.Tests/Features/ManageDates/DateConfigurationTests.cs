using System;
using Bravo.Core.Features.ManageDates;
using Dax.Template.Enums;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateConfigurationTests
{
    [Theory]
    [InlineData(nameof(DateScanMode.Full), 127)]
    [InlineData(nameof(DateScanMode.SelectedColumns), 1)]
    [InlineData(nameof(DateScanMode.ActiveRelationships), 2)]
    [InlineData(nameof(DateScanMode.InactiveRelationships), 4)]
    public void WithScan_SetsNumberThatModelsStore(string mode, int autoScan)
    {
        var scanMode = Enum.Parse<DateScanMode>(mode);

        var configuration = new DateConfiguration().WithScan(scanMode, []);

        Assert.Equal(autoScan, (int)configuration.AutoScan!);
        Assert.Equal(scanMode, configuration.ScanMode);
    }

    [Theory]
    [InlineData(nameof(DateScanMode.Full), false)]
    [InlineData(nameof(DateScanMode.SelectedColumns), true)]
    [InlineData(nameof(DateScanMode.ActiveRelationships), true)]
    [InlineData(nameof(DateScanMode.InactiveRelationships), true)]
    [InlineData(nameof(DateScanMode.Combined), true)]
    public void WithScan_DropsColumnsOnlyInFullScan(string mode, bool keepsColumns)
    {
        var configuration = new DateConfiguration().WithScan(
            Enum.Parse<DateScanMode>(mode),
            ["'Sales'[Order Date]"]);

        Assert.Equal(keepsColumns ? ["'Sales'[Order Date]"] : [], configuration.OnlyTablesColumns);
    }

    [Theory]
    [InlineData(null, nameof(DateScanMode.Full))]
    [InlineData(0, nameof(DateScanMode.Full))]
    [InlineData(3, nameof(DateScanMode.Combined))]
    [InlineData(6, nameof(DateScanMode.Combined))]
    [InlineData(126, nameof(DateScanMode.Combined))]
    public void ScanMode_DescribesNumbersThatPageDoesNotOffer(int? autoScan, string expectedMode)
    {
        var configuration = new DateConfiguration
        {
            AutoScan = (AutoScanEnum?)autoScan,
        };

        Assert.Equal(expectedMode, configuration.ScanMode.ToString());
    }

    [Fact]
    public void WithScan_TurnsScanOffOnlyWhileBothYearsAreFixed()
    {
        var configuration = new DateConfiguration
        {
            FirstYear = 2020,
            LastYear = 2026,
        };

        string[] columns = ["'Sales'[Order Date]"];
        var withBothYears = configuration.WithScan(DateScanMode.Full, columns);
        var withFirstYear = (withBothYears with { LastYear = null }).WithScan(withBothYears.ScanMode, columns);

        Assert.Equal(AutoScanEnum.Disabled, withBothYears.AutoScan);
        // The user chose them before fixing the years.
        Assert.Equal(columns, withBothYears.OnlyTablesColumns);
        Assert.Equal(AutoScanEnum.Full, withFirstYear.AutoScan);
        Assert.Empty(withFirstYear.OnlyTablesColumns!);
    }
}
