using System;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Host.Features.ManageDates;
using Bravo.Tests.Shared;
using Dax.Template.Enums;
using Xunit;

namespace Bravo.Host.Tests.Features.ManageDates;

public sealed class DateOptionsInfoTests
{
    private readonly DateTemplateProvider _templateProvider = SampleDateTemplate.CreateProvider();

    public DateOptionsInfoTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    [Fact]
    public async Task ToDateConfiguration_KeepsEveryOption()
    {
        var template = await FindTemplateAsync("Config-07");
        var configuration = template.Configuration with
        {
            IsoFormat = "en-GB",
            IsoTranslation = "it-IT",
            AutoScan = AutoScanEnum.SelectedTablesColumns,
            OnlyTablesColumns = ["'Sales'[Order Date]"],
            IsoCountry = "IT",
            FirstYear = 2020,
            AutoNaming = AutoNamingEnum.Suffix,
            TargetMeasures = ["Total Amount"],
            Defaults = new DateDefaults
            {
                FirstFiscalMonth = 7,
                FirstDayOfWeek = DayOfWeek.Saturday,
                TypeStartFiscalYear = TypeStartFiscalYear.FirstDayOfFiscalYear,
                QuarterWeekType = QuarterWeekType.Weekly544,
                WeeklyType = WeeklyType.Nearest,
            },
            DateTableName = "Calendar",
            DateReferenceTableName = "Calendar Definition",
            HolidaysEnabled = true,
            HolidaysTableName = "Days Off",
            HolidaysDefinitionTableName = "Days Off Definition",
            TimeIntelligenceEnabled = false,
        };

        var options = new DateOptionsInfo(configuration);

        Assert.Equal(configuration, options.ToDateConfiguration(template));
    }

    [Fact]
    public async Task ToDateConfiguration_KeepsBothYears()
    {
        var template = await FindTemplateAsync("Config-01");
        var options = new DateOptionsInfo(template.Configuration with { FirstYear = 2020, LastYear = 2026 });

        var configuration = options.ToDateConfiguration(template);

        Assert.Equal(2020, configuration.FirstYear);
        Assert.Equal(2026, configuration.LastYear);
        Assert.Equal(AutoScanEnum.Disabled, configuration.AutoScan);
    }

    /// <summary>
    /// A custom template, or somebody who edits the model, can use any number.
    /// </summary>
    [Fact]
    public void Constructor_LeavesOutUnknownValues()
    {
        var configuration = new DateConfiguration
        {
            AutoNaming = (AutoNamingEnum)5,
            Defaults = new DateDefaults
            {
                FirstFiscalMonth = 7,
                FirstDayOfWeek = (DayOfWeek)9,
                TypeStartFiscalYear = (TypeStartFiscalYear)2,
                QuarterWeekType = (QuarterWeekType)455,
                WeeklyType = (WeeklyType)2,
            },
        };

        var options = new DateOptionsInfo(configuration);

        Assert.Null(options.AutoNaming);
        Assert.Equal(new DateDefaultsInfo(FirstFiscalMonth: 7), options.Defaults);
    }

    private async Task<DateTemplate> FindTemplateAsync(string id)
    {
        return (await _templateProvider.FindAsync(id, TestContext.Current.CancellationToken)).Value;
    }
}
