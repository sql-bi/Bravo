using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Features.ManageDates;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Tests.Shared;
using Dax.Template.Enums;
using Microsoft.AnalysisServices.Tabular;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateTemplateProviderTests : IDisposable
{
    private static readonly string[] s_ids =
        ["Config-01", "Config-02", "Config-03", "Config-04", "Config-05", "Config-06", "Config-07"];

    private readonly DataFolder _dataFolder;
    private readonly TemporaryFolder _folder = new();
    private readonly string _organizationFolder;
    private readonly DateTemplateProvider _templateProvider;
    private readonly UserDateTemplates _userTemplates;

    public DateTemplateProviderTests()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The library can only load templates from Windows paths.");

        _dataFolder = new DataFolder(Path.Combine(_folder.Path, "Data"));
        _organizationFolder = Directory.CreateDirectory(Path.Combine(_folder.Path, "Organization")).FullName;
        _templateProvider = CreateProvider(new ApplicationPolicies());
        _userTemplates = new UserDateTemplates(new UserSettingsFile(_dataFolder));
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _folder.Dispose();
    }

    [Fact]
    public async Task GetChoices_ReturnsTemplatesWithTheirInitialOptions()
    {
        var configurations = await GetConfigurationsAsync(CreateModel());

        Assert.Equal(s_ids, configurations.Select(configuration => configuration.Name));
        Assert.All(configurations, configuration =>
        {
            Assert.False(configuration.IsCurrent);
            Assert.False(configuration.IsCustom);
            Assert.Null(configuration.IsoFormat);
            Assert.Null(configuration.IsoTranslation);
            Assert.Equal(AutoScanEnum.Full, configuration.AutoScan);
            Assert.Equal([], configuration.OnlyTablesColumns);
            Assert.Null(configuration.FirstYear);
            Assert.Null(configuration.LastYear);
            Assert.Equal("US", configuration.IsoCountry);
            Assert.Equal([], configuration.TargetMeasures);
            Assert.Equal("Date", configuration.DateTableName);
            Assert.Equal("DateAutoTemplate", configuration.DateReferenceTableName);
            Assert.False(configuration.HolidaysEnabled);
            Assert.True(configuration.TimeIntelligenceAvailable);
            Assert.True(configuration.TimeIntelligenceEnabled);
        });
        Assert.All(configurations[..6], configuration => Assert.Equal(AutoNamingEnum.Prefix, configuration.AutoNaming));
        Assert.Null(configurations[6].AutoNaming);
    }

    [Fact]
    public async Task GetChoices_ReturnsHolidaysOnlyForTemplatesThatHaveThem()
    {
        var configurations = await GetConfigurationsAsync(CreateModel());

        foreach (var configuration in configurations)
        {
            var isMonthly = configuration.Name is "Config-03" or "Config-04";
            Assert.Equal(!isMonthly, configuration.HolidaysAvailable);
            Assert.Equal(isMonthly ? null : "Holidays", configuration.HolidaysTableName);
            Assert.Equal(isMonthly ? null : "HolidaysDefinition", configuration.HolidaysDefinitionTableName);
        }
    }

    [Theory]
    [InlineData("en-US", DayOfWeek.Sunday)]
    [InlineData("it-IT", DayOfWeek.Monday)]
    public async Task GetChoices_StartsYearInJanuaryAndWeekAsInWindows(string culture, DayOfWeek firstDayOfWeek)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);

        var configurations = await GetConfigurationsAsync(CreateModel());

        var defaults = configurations.ToDictionary(
            configuration => configuration.Name!,
            configuration => configuration.Defaults);
        Assert.Equal(new DateDefaults { FirstDayOfWeek = firstDayOfWeek }, defaults["Config-01"]);
        // This template says July.
        var fiscalDefaults = new DateDefaults { FirstFiscalMonth = 1, FirstDayOfWeek = firstDayOfWeek };
        Assert.Equal(fiscalDefaults, defaults["Config-02"]);
        Assert.Equal(new DateDefaults { MonthsInYear = 12 }, defaults["Config-03"]);
        var weeklyDefaults = fiscalDefaults with
        {
            TypeStartFiscalYear = TypeStartFiscalYear.LastDayOfFiscalYear,
            QuarterWeekType = QuarterWeekType.Weekly445,
            WeeklyType = WeeklyType.Last,
            WorkingDayType = "Working day",
            NonWorkingDayType = "Non-working day",
        };
        Assert.Equal(weeklyDefaults, defaults["Config-07"]);
    }

    [Fact]
    public async Task GetChoices_ReturnsOptionsOfModelFirst()
    {
        // The address of the template is the one of another user.
        var configurations = await GetConfigurationsAsync(SampleDateModel.Create());

        Assert.Equal(["Config-07", .. s_ids[..6]], configurations.Select(configuration => configuration.Name));
        Assert.Equal(
            [true, false, false, false, false, false, false],
            configurations.Select(configuration => configuration.IsCurrent));
    }

    [Fact]
    public async Task GetChoices_ReturnsEveryTemplateAfterCustomOne()
    {
        var model = SampleDateModel.Create();
        // The name of the file is the one of a template that comes with Bravo.
        SampleDateModel.SetOption(model, "isCustom", true);

        var configurations = await GetConfigurationsAsync(model);

        Assert.True(configurations[0].IsCustom);
        Assert.Equal(s_ids, configurations[1..].Select(configuration => configuration.Name));
    }

    /// <summary>
    /// Bravo 1.x needs an absolute address, but reads only the name of the file.
    /// </summary>
    [Fact]
    public async Task GetChoices_ReturnsAddressesWithoutFolder()
    {
        var configurations = await GetConfigurationsAsync(CreateModel());

        Assert.Equal(
            s_ids.Select(id => $"file:///{id}.template.json"),
            configurations.Select(configuration => configuration.TemplateUri));
    }

    /// <summary>
    /// The templates of users have the same links, and Visual Studio Code reads the schemas from there.
    /// </summary>
    [Fact]
    public void Templates_LinkToSchemasOfRepository()
    {
        const string Address = "https://raw.githubusercontent.com/sql-bi/Bravo/main/src/Assets/ManageDates/Schemas/";
        var schemas = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Schemas"));
        var files = Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "DateTemplates"));

        var links = files.Select(file => (string?)JsonNode.Parse(File.ReadAllText(file))!["$schema"]).OfType<string>();

        Assert.Equal(
            schemas.Select(schema => Address + Path.GetFileName(schema)).Order(),
            links.Distinct().Order());
    }

    [Fact]
    public async Task GetChoices_ReturnsOnlyOptionsOfModelIfPolicyTurnsTemplatesOff()
    {
        var templateProvider = CreateProvider(new ApplicationPolicies { BuiltInTemplatesEnabled = false });

        Assert.Empty((await GetChoicesAsync(templateProvider, current: null)).Items);
        var choices = await GetChoicesAsync(templateProvider, DateConfigurationProperty.Read(SampleDateModel.Create()));
        var current = Assert.Single(choices.Items);
        Assert.True(current.Configuration.IsCurrent);
        Assert.Equal("Config-07", current.TemplateId);
    }

    [Theory]
    [InlineData("file:///C:/Users/user/AppData/Local/Bravo/.temp/ManageDates/Templates/Config-02.template.json")]
    [InlineData(@"C:\Users\user\AppData\Local\Bravo\.temp\ManageDates\Templates\Config-02.template.json")]
    [InlineData("file:///Config-02.template.json")]
    [InlineData("tmdl:///Config-02.template.json")]
    [InlineData("Config-02.template.json")]
    [InlineData("config-02.TEMPLATE.json")]
    public async Task GetChoices_RecognizesTemplatesOfBravoByNameOfFile(string address)
    {
        var configuration = new DateConfiguration
        {
            TemplateUri = address,
        };

        Assert.Equal("Config-02", (await GetChoicesAsync(_templateProvider, configuration)).Items[0].TemplateId);

        var customConfiguration = configuration with
        {
            IsCustom = true,
            Name = "Config-02",
        };
        var choices = await GetChoicesAsync(_templateProvider, customConfiguration);
        Assert.Equal(8, choices.Items.Count);
        var error = (await _templateProvider.FindAsync(choices.Items[0].TemplateId, CancellationToken)).Error;
        Assert.Equal(ManageDatesErrors.TemplateNotFound("Config-02"), error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("file:///C:/Templates/Company.template.json")]
    public async Task GetChoices_ReturnsNoIdForTemplateThatBravoDoesNotHave(string? address)
    {
        var choices = await GetChoicesAsync(_templateProvider, new DateConfiguration { TemplateUri = address });

        Assert.Null(choices.Items[0].TemplateId);
        var error = (await _templateProvider.FindAsync(null, CancellationToken)).Error;
        Assert.Equal("manage-dates/template-not-found", error?.Code);
    }

    /// <summary>
    /// A template that can't be read has no effect on the others. In Bravo 1.x it hid some of them, or all.
    /// </summary>
    [Fact]
    public async Task GetChoices_ReturnsTemplatesOfOrganizationAndThenOfUser()
    {
        SampleDateTemplate.SaveFile(_organizationFolder, "Broken.package.json", "{");
        SampleDateTemplate.SavePackage(_organizationFolder, "Contoso");
        SampleDateTemplate.SavePackage(Path.Combine(_organizationFolder, "Archive"), "Old");
        AddUserTemplate(SampleDateTemplate.SaveFile(_folder.Path, "Broken.package.json", "{"), "Broken");
        AddUserTemplate(Path.Combine(_folder.Path, "Gone.package.json"), "Gone");
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Name in the list");

        var choices = await GetChoicesAsync(_templateProvider, current: null);

        Assert.True(choices.IsComplete);
        Assert.Null(choices.OrganizationError);
        Assert.Equal(["Contoso", "Sales"], choices.Items.Skip(7).Select(choice => choice.Configuration.Name));
        Assert.Equal(
            [DateTemplateType.Organization, DateTemplateType.User],
            choices.Items.Skip(7).Select(choice => choice.Type!.Value));
        Assert.All(choices.Items.Take(7), choice => Assert.Null(choice.Type));
        Assert.Equal("Sales", (await FindAsync(choices.Items[8])).Value.Configuration.Name);
    }

    /// <summary>
    /// An organization can hand out its own templates and forbid all the others.
    /// </summary>
    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, null, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    public async Task GetChoices_HidesOnlyTemplatesOfUser(bool setting, bool? policy, bool canUse)
    {
        SampleDateTemplate.SavePackage(_organizationFolder, "Contoso");
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales");
        new UserSettingsFile(_dataFolder).Update(settings => settings with { CustomTemplatesEnabled = setting });
        var templateProvider = CreateProvider(new ApplicationPolicies { CustomTemplatesEnabled = policy });

        var choices = await GetChoicesAsync(templateProvider, current: null);

        Assert.Equal(
            canUse ? ["Contoso", "Sales"] : ["Contoso"],
            choices.Items.Skip(7).Select(choice => choice.Configuration.Name));
    }

    /// <summary>
    /// macOS, for example, leaves hidden files next to the ones that it copies to a server.
    /// </summary>
    [Fact]
    public async Task GetChoices_LeavesOutHiddenFilesOfOrganization()
    {
        var path = SampleDateTemplate.SavePackage(_organizationFolder, "Hidden");
        File.SetAttributes(path, FileAttributes.Hidden);

        Assert.Equal(7, (await GetChoicesAsync(_templateProvider, current: null)).Items.Count);
    }

    [Fact]
    public async Task GetChoices_ReturnsErrorIfFolderOfOrganizationIsMissing()
    {
        Directory.Delete(_organizationFolder);
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales");

        var choices = await GetChoicesAsync(_templateProvider, current: null);

        Assert.Equal(8, choices.Items.Count);
        Assert.True(choices.IsComplete);
        Assert.Equal("manage-dates/organization-templates-not-readable", choices.OrganizationError?.Code);
    }

    /// <summary>
    /// The user has the same file in the list, and so does the organization.
    /// </summary>
    [Fact]
    public async Task GetChoices_ReturnsTemplateOfReportOnce()
    {
        var path = SampleDateTemplate.SavePackage(_organizationFolder, "Contoso");
        AddUserTemplate(path, "Contoso");
        var current = CreateStoredConfiguration(path, "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, current);

        Assert.Equal(8, choices.Items.Count);
        Assert.Same(current, choices.Items[0].Configuration);
        Assert.Equal(path, (await FindAsync(choices.Items[0])).Value.Configuration.TemplatePath);
    }

    /// <summary>
    /// The author of the report has the template in another folder. The user's template wins over the organization's,
    /// as in Bravo 1.x, and the report keeps the address, which still works for the author.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetChoices_FindsTemplateThatHasMovedByName(bool isInListOfUser)
    {
        SampleDateTemplate.SavePackage(_organizationFolder, "Contoso", "Config-02");
        if (isInListOfUser)
        {
            AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Contoso", "Config-07"), "Contoso");
        }

        var current = CreateStoredConfiguration(@"C:\Users\author\Contoso.package.json", "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, current);
        var template = await FindAsync(choices.Items[0]);

        // If the user has one too, the organization's is a different template.
        Assert.Equal(isInListOfUser ? 9 : 8, choices.Items.Count);
        Assert.All(choices.Items.Skip(8), choice => Assert.Equal(DateTemplateType.Organization, choice.Type));
        Assert.Equal(current.TemplateUri, template.Value.Configuration.TemplateUri);
        Assert.Equal(isInListOfUser, template.Value.Configuration.Defaults.QuarterWeekType is not null);
    }

    /// <summary>
    /// The author has changed the name of the template between the two reports.
    /// </summary>
    [Fact]
    public async Task Find_DistinguishesReportsWithSameMissingFile()
    {
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Old"), "Old");
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "New"), "New");
        const string Path = @"C:\Users\author\Contoso.package.json";

        var oldChoices = await GetChoicesAsync(_templateProvider, CreateStoredConfiguration(Path, "Old"));
        var newChoices = await GetChoicesAsync(_templateProvider, CreateStoredConfiguration(Path, "New"));

        Assert.Equal("Old", (await FindAsync(oldChoices.Items[0])).Value.Configuration.Name);
        Assert.Equal("New", (await FindAsync(newChoices.Items[0])).Value.Configuration.Name);
    }

    /// <summary>
    /// The author has renamed the template in the workspace, so the Visual Studio Code extension builds another
    /// package. The user's list still has the old one.
    /// </summary>
    [Fact]
    public async Task GetChoices_ReturnsPackageThatExtensionBuildsNow()
    {
        var oldPath = SampleDateTemplate.SaveWorkspace(_folder.Path, "Contoso", "Contoso", sourceName: "Contoso 2027");
        var packageFolder = Path.GetDirectoryName(oldPath)!;
        AddUserTemplate(oldPath, "Contoso");
        Assert.Equal("Contoso", (await GetChoicesAsync(_templateProvider, current: null)).Items[^1].Configuration.Name);

        var newPath = SampleDateTemplate.SavePackage(packageFolder, "Contoso 2027");
        Assert.Equal(
            "Contoso 2027",
            (await GetChoicesAsync(_templateProvider, current: null)).Items[^1].Configuration.Name);

        // A report that already uses the old template keeps it, even if the report comes from another computer.
        string[] addresses = [oldPath, @"C:\Users\author\Contoso.package.json"];
        foreach (var address in addresses)
        {
            var choices = await GetChoicesAsync(_templateProvider, CreateStoredConfiguration(address, "Contoso"));
            Assert.Equal("Contoso", (await FindAsync(choices.Items[0])).Value.Configuration.Name);
            Assert.Equal("Contoso 2027", choices.Items[^1].Configuration.Name);
        }

        // A user who has added both packages wants both.
        AddUserTemplate(newPath, "Contoso 2027");
        Assert.Equal(
            ["Contoso", "Contoso 2027"],
            (await GetChoicesAsync(_templateProvider, current: null)).Items.TakeLast(2)
                .Select(choice => choice.Configuration.Name));
    }

    /// <summary>
    /// The author goes on with the template, but the user wants the copy that was approved.
    /// </summary>
    [Theory]
    [InlineData("approved", "Contoso.package.json")]
    [InlineData("dist", "Contoso approved.package.json")]
    public async Task GetChoices_ReturnsCopyThatUserHasAdded(string folderName, string fileName)
    {
        var builtPath = SampleDateTemplate.SaveWorkspace(_folder.Path, "Contoso", "Contoso");
        var copyFolder = Directory.CreateDirectory(Path.Combine(_folder.Path, "Contoso", folderName)).FullName;
        var copyPath = Path.Combine(copyFolder, fileName);
        File.Copy(builtPath, copyPath);
        AddUserTemplate(copyPath, "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, current: null);

        Assert.Equal(copyPath, choices.Items[^1].Configuration.TemplatePath);
    }

    /// <summary>
    /// The author builds several templates from one workspace by changing the name in the source.
    /// </summary>
    [Fact]
    public async Task GetChoices_ReturnsEveryPackageOfWorkspaceThatUserHasAdded()
    {
        var path = SampleDateTemplate.SaveWorkspace(_folder.Path, "FY24", "FY24", sourceName: "Draft");
        AddUserTemplate(path, "FY24");
        AddUserTemplate(SampleDateTemplate.SavePackage(Path.GetDirectoryName(path)!, "FY25"), "FY25");
        SampleDateTemplate.SavePackage(Path.GetDirectoryName(path)!, "Draft");

        var choices = await GetChoicesAsync(_templateProvider, current: null);

        Assert.Equal(["FY24", "FY25"], choices.Items.TakeLast(2).Select(choice => choice.Configuration.Name));
    }

    /// <summary>
    /// The user also has the workspace, but it isn't built yet.
    /// </summary>
    [Fact]
    public async Task Find_IgnoresWorkspaceWithoutPackage()
    {
        var builtPath = SampleDateTemplate.SaveWorkspace(_folder.Path, "Contoso", "Contoso");
        File.Delete(builtPath);
        _userTemplates.Add(new UserDateTemplateEntry
        {
            Name = "Contoso",
            WorkspacePath = Path.Combine(_folder.Path, "Contoso"),
        });
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Contoso"), "Contoso");

        var choices = await GetChoicesAsync(
            _templateProvider,
            CreateStoredConfiguration(@"C:\Users\author\Contoso.package.json", "Contoso"));

        Assert.True((await FindAsync(choices.Items[0])).IsSuccess);
    }

    /// <summary>
    /// The organization's template could be a different one.
    /// </summary>
    [Fact]
    public async Task Find_DoesNotReplaceDamagedTemplateOfUser()
    {
        SampleDateTemplate.SavePackage(_organizationFolder, "Contoso");
        AddUserTemplate(SampleDateTemplate.SaveFile(_folder.Path, "Contoso.package.json", "{"), "Contoso");
        var current = CreateStoredConfiguration(@"C:\Users\author\Contoso.package.json", "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, current);

        Assert.Equal(9, choices.Items.Count);
        Assert.Equal("manage-dates/template-not-readable", (await FindAsync(choices.Items[0])).Error?.Code);
    }

    /// <summary>
    /// The list still has the old path of a file that the user has moved. Another entry has only the workspace, as in
    /// Bravo 1.x.
    /// </summary>
    [Fact]
    public async Task Find_IgnoresOtherEntriesForSameTemplate()
    {
        var path = SampleDateTemplate.SaveWorkspace(_folder.Path, "Contoso", "Contoso");
        AddUserTemplate(Path.Combine(_folder.Path, "Contoso.package.json"), "Contoso");
        _userTemplates.Add(new UserDateTemplateEntry
        {
            Name = "Contoso",
            WorkspacePath = Path.Combine(_folder.Path, "Contoso"),
        });
        AddUserTemplate(path, "Contoso");
        var current = CreateStoredConfiguration(@"C:\Users\author\Contoso.package.json", "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, current);

        Assert.Equal(3, _userTemplates.Read().Count);
        Assert.Equal(8, choices.Items.Count);
        Assert.True((await FindAsync(choices.Items[0])).IsSuccess);
    }

    /// <summary>
    /// The folder of the organization is on a server that doesn't answer.
    /// </summary>
    [Fact]
    public async Task Find_ReadsFolderOfOrganizationOnlyIfUserDoesNotHaveTemplate()
    {
        using var slowFile = new SlowFile(".package.json");
        var folder = Path.GetDirectoryName(slowFile.Path)!;
        var templateProvider = CreateProvider(new ApplicationPolicies(), folder);
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales");
        var current = CreateStoredConfiguration(@"C:\Users\author\Sales.package.json", "Sales");

        var choices = await templateProvider.GetChoicesAsync(current, TimeSpan.FromSeconds(3), CancellationToken);
        var template = await templateProvider.FindAsync(choices.Items[0].TemplateId, CancellationToken);

        Assert.False(choices.IsComplete);
        // The user's template has the name of the one that the report uses, which is already in the list.
        Assert.Equal(8, choices.Items.Count);
        Assert.Equal("Sales", template.Value.Configuration.Name);
    }

    [Fact]
    public async Task Find_ReturnsErrorIfSeveralTemplatesHaveName()
    {
        AddUserTemplate(SampleDateTemplate.SavePackage(Path.Combine(_folder.Path, "A"), "Contoso"), "Contoso");
        AddUserTemplate(SampleDateTemplate.SavePackage(Path.Combine(_folder.Path, "B"), "Contoso"), "Contoso");
        var current = CreateStoredConfiguration(@"C:\Users\author\Contoso.package.json", "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, current);

        // The user has to choose one of the two.
        Assert.Equal(10, choices.Items.Count);
        var error = (await FindAsync(choices.Items[0])).Error;
        Assert.Equal(ManageDatesErrors.TemplateNameNotUnique("Contoso"), error);
    }

    [Fact]
    public async Task Find_ReturnsReasonForTemplateOfReportThatIsDamaged()
    {
        var path = SampleDateTemplate.SaveFile(_folder.Path, "Contoso.package.json", "{");
        AddUserTemplate(SampleDateTemplate.SavePackage(Path.Combine(_folder.Path, "Other"), "Contoso"), "Contoso");

        var choices = await GetChoicesAsync(_templateProvider, CreateStoredConfiguration(path, "Contoso"));

        Assert.Equal("manage-dates/template-not-readable", (await FindAsync(choices.Items[0])).Error?.Code);
    }

    /// <summary>
    /// The page can ask only for what Bravo has shown it.
    /// </summary>
    [Fact]
    public async Task Find_RefusesTemplateThatPageDoesNotKnow()
    {
        var path = SampleDateTemplate.SavePackage(_folder.Path, "Sales");

        var error = (await _templateProvider.FindAsync(DateTemplate.CreateId(path), CancellationToken)).Error;
        Assert.Equal("manage-dates/template-not-found", error?.Code);

        var choice = (await _templateProvider.OpenAsync(path, CancellationToken)).Value;
        Assert.Null(choice.Type);
        Assert.Equal("Sales", (await FindAsync(choice)).Value.Configuration.Name);
        Assert.Empty(_userTemplates.Read());
    }

    [Fact]
    public async Task GetChoices_DoesNotWaitForSlowFile()
    {
        using var slowFile = new SlowFile(".package.json");
        AddUserTemplate(slowFile.Path, "Slow");
        AddUserTemplate(SampleDateTemplate.SavePackage(_folder.Path, "Sales"), "Sales");

        var choices = await _templateProvider.GetChoicesAsync(
            current: null,
            TimeSpan.FromSeconds(3),
            CancellationToken);
        var allChoices = GetChoicesAsync(_templateProvider, current: null);

        Assert.False(choices.IsComplete);
        Assert.Equal("Sales", Assert.Single(choices.Items.Skip(7)).Configuration.Name);
        await Task.Delay(TimeSpan.FromMilliseconds(500), CancellationToken);
        Assert.False(allChoices.IsCompleted);

        slowFile.Dispose();
        Assert.True((await allChoices).IsComplete);
        Assert.Equal(8, (await allChoices).Items.Count);
    }

    private static DateConfiguration CreateStoredConfiguration(string path, string name)
    {
        return new DateConfiguration
        {
            TemplateUri = new Uri(path).AbsoluteUri,
            IsCurrent = true,
            IsCustom = true,
            Name = name,
        };
    }

    private static Task<DateTemplateChoices> GetChoicesAsync(
        DateTemplateProvider templateProvider,
        DateConfiguration? current)
    {
        return templateProvider.GetChoicesAsync(current, Timeout.InfiniteTimeSpan, CancellationToken);
    }

    private static Model CreateModel()
    {
        return SampleVpaxFile.CreateDatabase().Model;
    }

    private void AddUserTemplate(string path, string name)
    {
        _userTemplates.Add(new UserDateTemplateEntry { Path = path, Name = name });
    }

    private DateTemplateProvider CreateProvider(ApplicationPolicies policies, string? organizationFolder = null)
    {
        var allPolicies = policies with
        {
            CustomTemplatesOrganizationRepositoryPath = organizationFolder ?? _organizationFolder,
        };

        return SampleDateTemplate.CreateProvider(allPolicies, _dataFolder);
    }

    private Task<Result<DateTemplate>> FindAsync(DateTemplateChoice choice)
    {
        return _templateProvider.FindAsync(choice.TemplateId, CancellationToken);
    }

    private async Task<DateConfiguration[]> GetConfigurationsAsync(Model model)
    {
        var choices = await GetChoicesAsync(_templateProvider, DateConfigurationProperty.Read(model));

        return [.. choices.Items.Select(choice => choice.Configuration)];
    }
}
