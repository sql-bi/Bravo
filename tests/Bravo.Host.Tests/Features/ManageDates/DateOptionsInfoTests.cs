using System;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Policies;
using Bravo.Host.Features.ManageDates;
using Dax.Template.Enums;
using Xunit;

namespace Bravo.Host.Tests.Features.ManageDates;

public sealed class DateOptionsInfoTests
{
    private readonly DateTemplates _templates = new(ApplicationPolicies.None);

    public DateOptionsInfoTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");
    }

    [Fact]
    public void ToDateConfiguration_KeepsEveryOption()
    {
        var template = _templates.Find("Config-07")!;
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
    public void ToDateConfiguration_KeepsBothYears()
    {
        var template = _templates.Find("Config-01")!;
        var options = new DateOptionsInfo(template.Configuration with { FirstYear = 2020, LastYear = 2026 });

        var configuration = options.ToDateConfiguration(template);

        Assert.Equal(2020, configuration.FirstYear);
        Assert.Equal(2026, configuration.LastYear);
        Assert.Equal(AutoScanEnum.Disabled, configuration.AutoScan);
    }
}
