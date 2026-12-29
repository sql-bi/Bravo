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
    [InlineData(nameof(DateScanMode.ActiveRelationships), false)]
    [InlineData(nameof(DateScanMode.InactiveRelationships), false)]
    public void WithScan_KeepsColumnsOnlyIfUserChoosesThem(string mode, bool keepsColumns)
    {
        var configuration = new DateConfiguration().WithScan(
            Enum.Parse<DateScanMode>(mode),
            ["'Sales'[Order Date]"]);

        Assert.Equal(keepsColumns ? ["'Sales'[Order Date]"] : [], configuration.OnlyTablesColumns);
    }

    [Fact]
    public void WithScan_TurnsScanOffOnlyWhileBothYearsAreFixed()
    {
        var configuration = new DateConfiguration
        {
            FirstYear = 2020,
            LastYear = 2026,
        };

        var withBothYears = configuration.WithScan(DateScanMode.Full, []);
        var withFirstYear = (withBothYears with { LastYear = null }).WithScan(withBothYears.ScanMode, []);

        Assert.Equal(AutoScanEnum.Disabled, withBothYears.AutoScan);
        Assert.Equal(AutoScanEnum.Full, withFirstYear.AutoScan);
    }
}
