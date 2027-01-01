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
    [InlineData(nameof(DateScanMode.Custom), true)]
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
    [InlineData(3, nameof(DateScanMode.Custom))]
    [InlineData(6, nameof(DateScanMode.Custom))]
    [InlineData(126, nameof(DateScanMode.Custom))]
    public void ScanMode_DescribesNumbersThatPageDoesNotOffer(int? autoScan, string expectedMode)
    {
        var configuration = new DateConfiguration
        {
            AutoScan = (AutoScanEnum?)autoScan,
        };

        Assert.Equal(expectedMode, configuration.ScanMode.ToString());
    }

    /// <summary>
    /// Bravo 1.x turned the scan off and forgot to turn it on again. Only a custom template can have it off on purpose.
    /// </summary>
    [Theory]
    [InlineData(true, null, nameof(DateScanMode.Custom))]
    [InlineData(true, 2026, nameof(DateScanMode.Full))]
    [InlineData(false, null, nameof(DateScanMode.Full))]
    public void ScanMode_KeepsScanOffOnlyForCustomTemplate(bool isCustom, int? lastYear, string expectedMode)
    {
        var configuration = new DateConfiguration
        {
            IsCustom = isCustom,
            AutoScan = AutoScanEnum.Disabled,
            FirstYear = 2020,
            LastYear = lastYear,
        };

        Assert.Equal(expectedMode, configuration.ScanMode.ToString());
    }

    [Theory]
    [InlineData("file:///C:/Templates/R%26D%20dates.package.json", @"C:\Templates\R&D dates.package.json")]
    [InlineData("file://server/share/Sales.package.json", @"\\server\share\Sales.package.json")]
    [InlineData(@"C:\Templates\Sales.package.json", @"C:\Templates\Sales.package.json")]
    [InlineData("file:///Sales.package.json", null)]
    [InlineData("Sales.package.json", null)]
    [InlineData("tmdl:///Sales.package.json", null)]
    [InlineData("https://contoso.com/Sales.package.json", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void TemplatePath_IsOnlyForCompletePaths(string? address, string? expectedPath)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The paths are those of Windows.");

        Assert.Equal(expectedPath, new DateConfiguration { TemplateUri = address }.TemplatePath);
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
