using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Resources;
using System.Runtime.Loader;
using Bravo.Platform.Windows.PowerBIDesktop;
using Xunit;

namespace Bravo.Platform.Windows.Tests.PowerBIDesktop;

public sealed class PowerBIDesktopWindowTitleTests
{
    private const string ResourceFileName = "Microsoft.PowerBI.Client.Windows.Resources.dll";
    private const string StringResourcesPrefix = "Microsoft.PowerBI.Client.Windows.PowerBIStringResources.";

    // The separators of the PowerBIWindowTitle resource: hyphen-minus, en dash and em dash between spaces, en dash
    // without spaces, no-break space and em dash.
    [Theory]
    [InlineData("Sales - Power BI Desktop")]
    [InlineData("Sales – Power BI Desktop")]
    [InlineData("Sales — Power BI Desktop")]
    [InlineData("Sales–Power BI Desktop")]
    [InlineData("Sales — Power BI Desktop")]
    public void GetReportName_TitleThatEndsWithTheProductName_ReturnsTheNameBeforeTheSeparator(string title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal("Sales", name);
    }

    [Theory]
    [InlineData("Sales - Power BI Desktop (September 2025)", "Sales")]
    [InlineData("Sales – Power BI Desktop (septembre 2025)", "Sales")]
    [InlineData("Model - Dev - Power BI Desktop (January 2026)", "Model - Dev")]
    public void GetReportName_TitleOfTheEditionForReportServer_ReturnsTheNameBeforeTheSeparator(string title, string expected)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("Sales")]
    [InlineData("Sales - 2026")]
    [InlineData("Sales - Power BI Desktop - draft")]
    [InlineData("Sales - Power BI Desktop 2025")]
    [InlineData("Sales - Power BI Desktop (draft) notes")]
    [InlineData("Sales − Power BI Desktop")]
    [InlineData("Notes on Power BI Desktop")]
    [InlineData("Power BI Desktop")]
    [InlineData("Power BI Desktop (September 2025)")]
    public void GetReportName_TitleWithoutTheSuffix_ReturnsTheTitle(string title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(title, name);
    }

    [Theory]
    [InlineData("Model - Dev - Power BI Desktop", "Model - Dev")]
    [InlineData("Sales - Power BI Desktop (copy) - Power BI Desktop", "Sales - Power BI Desktop (copy)")]
    [InlineData("Sales [Read-Only] - Power BI Desktop", "Sales [Read-Only]")]
    [InlineData("  Sales - Power BI Desktop  ", "Sales")]
    public void GetReportName_NameWithSeparatorsOrSpaces_KeepsThemInTheName(string title, string expected)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void GetReportName_NoTitle_ReturnsNull(string? title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Null(name);
    }

    // Formats the PowerBIWindowTitle resource of every language of the installed Power BI Desktop as Power BI
    // Desktop does: {0} the report name, {1} the product name, with the release in the edition for Power BI Report
    // Server. The files of the Microsoft Store build, under WindowsApps, deny read access.
    [Fact]
    public void GetReportName_TitleInEveryInstalledLanguage_ReturnsTheName()
    {
        var files = FindResourceFiles();
        Assert.SkipWhen(files.Count == 0, "Power BI Desktop is not installed in Program Files.");

        foreach (var file in files)
        {
            var format = ReadWindowTitleFormat(file);
            foreach (var productName in (string[])["Power BI Desktop", "Power BI Desktop (September 2025)"])
            {
                var title = string.Format(CultureInfo.InvariantCulture, format, "Contoso", productName);

                Assert.True(PowerBIDesktopWindowTitle.GetReportName(title) == "Contoso", $"\"{title}\" in {file}");
            }
        }
    }

    private static List<string> FindResourceFiles()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] folders =
        [
            Path.Combine(programFiles, "Microsoft Power BI Desktop", "bin"),
            Path.Combine(programFiles, "Microsoft Power BI Desktop RS"),
        ];

        return
        [
            .. folders
                .Where(Directory.Exists)
                .SelectMany(folder => Directory.EnumerateFiles(folder, ResourceFileName, SearchOption.AllDirectories)),
        ];
    }

    // A satellite assembly of resources, with no code. The collectible AssemblyLoadContext unloads it.
    private static string ReadWindowTitleFormat(string file)
    {
        var context = new AssemblyLoadContext(name: null, isCollectible: true);
        try
        {
            var assembly = context.LoadFromAssemblyPath(file);
            var resourceName = assembly.GetManifestResourceNames()
                .Single(name => name.StartsWith(StringResourcesPrefix, StringComparison.Ordinal));
            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new ResourceReader(stream);
            var entry = reader.Cast<DictionaryEntry>().Single(entry => (string)entry.Key == "PowerBIWindowTitle");

            return (string)entry.Value!;
        }
        finally
        {
            context.Unload();
        }
    }
}
