using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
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
    private const string PackageName = "Microsoft.MicrosoftPowerBIDesktop";
    private const string ResourceFileName = "Microsoft.PowerBI.Client.Windows.Resources.dll";
    private const string StringResourcesPrefix = "Microsoft.PowerBI.Client.Windows.PowerBIStringResources.";

    // The separators of the PowerBIWindowTitle resource: hyphen-minus, en dash and em dash between spaces, en dash
    // without spaces, no-break space and em dash.
    [Theory]
    [InlineData("Sales - Power BI Desktop")]
    [InlineData("Sales \u2013 Power BI Desktop")]
    [InlineData("Sales \u2014 Power BI Desktop")]
    [InlineData("Sales\u2013Power BI Desktop")]
    [InlineData("Sales\u00A0\u2014 Power BI Desktop")]
    public void GetReportName_TitleThatEndsWithTheProductName_ReturnsTheNameBeforeTheSeparator(string title)
    {
        var name = PowerBIDesktopWindowTitle.GetReportName(title);

        Assert.Equal("Sales", name);
    }

    [Theory]
    [InlineData("Sales - Power BI Desktop (September 2025)", "Sales")]
    [InlineData("Sales \u2013 Power BI Desktop (septembre 2025)", "Sales")]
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
    [InlineData("Sales \u2212 Power BI Desktop")]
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

    // Formats the PowerBIWindowTitle resource of every language of the Power BI Desktop installed from the Microsoft
    // Store as Power BI Desktop does: {0} the report name, {1} the product name, with the release in the edition for
    // Power BI Report Server.
    [Fact]
    public void GetReportName_TitleInEveryInstalledLanguage_ReturnsTheName()
    {
        var files = FindResourceFiles();
        Assert.SkipWhen(files.Count == 0, "Power BI Desktop from the Microsoft Store is not installed.");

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

    // The package is installed in %ProgramFiles%\WindowsApps\<package full name>, one folder for each installed
    // version, as in Microsoft.MicrosoftPowerBIDesktop_2.160.1151.0_x64__8wekyb3d8bbwe, with the resources of each
    // language in bin\<culture>. Listing WindowsApps from a process that is not part of a package returns no package
    // folders, while the folder of a package can be read by its path: Get-AppxPackage gives that path,
    // InstallLocation.
    private static List<string> FindResourceFiles()
    {
        var start = new ProcessStartInfo(Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"))
        {
            ArgumentList = { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", $"(Get-AppxPackage -Name {PackageName}).InstallLocation" },
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        using var process = Process.Start(start);
        Assert.NotNull(process);
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"Get-AppxPackage ended with {process.ExitCode}: {output}");

        return
        [
            .. output
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(folder, "bin"), ResourceFileName, SearchOption.AllDirectories)),
        ];
    }

    // A satellite assembly of resources, with no code. The collectible AssemblyLoadContext unloads it.
    // LoadFromAssemblyPath fails with "Access is denied" on the files of a Microsoft Store package, which can be read
    // as a stream.
    private static string ReadWindowTitleFormat(string file)
    {
        var context = new AssemblyLoadContext(name: null, isCollectible: true);
        try
        {
            using var image = File.OpenRead(file);
            var assembly = context.LoadFromStream(image);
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
