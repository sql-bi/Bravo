using System;
using System.IO;
using Bravo.Core.Features.ManageDates;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.Features.ManageDates;

public sealed class DateTemplateWorkspaceTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose()
    {
        _folder.Dispose();
    }

    /// <summary>
    /// For a template called "My.Template", Bravo 1.x creates the folder My.Template with the files My.code-workspace
    /// and My.package.json.
    /// </summary>
    [Theory]
    [InlineData("Sales", "Sales")]
    [InlineData("My.Template", "My")]
    public void FindFolder_ReturnsFolderWhateverItsName(string folderName, string workspaceName)
    {
        var path = SampleDateTemplate.SaveWorkspace(_folder.Path, folderName, workspaceName);

        Assert.Equal(Path.Combine(_folder.Path, folderName), DateTemplateWorkspace.FindFolder(path));
    }

    [Fact]
    public void FindFolder_ReturnsNullForPackageOnItsOwn()
    {
        var path = SampleDateTemplate.SavePackage(Path.Combine(_folder.Path, "Shared", "dist"), "Sales");
        Assert.Null(DateTemplateWorkspace.FindFolder(path));

        // Somebody else's workspace: it has no template to edit.
        SampleDateTemplate.SaveFile(Path.Combine(_folder.Path, "Shared"), "Other.code-workspace", "{}");
        Assert.Null(DateTemplateWorkspace.FindFolder(path));

        Assert.Null(DateTemplateWorkspace.FindFolder(@"C:\Sales.package.json"));
    }

    [Fact]
    public void FindPackage_ReturnsOnlyPackage()
    {
        var path = SampleDateTemplate.SaveWorkspace(_folder.Path, "Sales", "Sales");

        Assert.Equal(path, FindPackage("Renamed").Value);
    }

    [Fact]
    public void FindPackage_PrefersPackageWithNameOfWorkspace()
    {
        var path = SampleDateTemplate.SaveWorkspace(_folder.Path, "Sales", "Sales");
        SampleDateTemplate.SavePackage(Path.GetDirectoryName(path)!, "Sales 2026");

        Assert.Equal(path, FindPackage("sales").Value, ignoreCase: true);
        Assert.Equal("manage-dates/workspace-package-not-found", FindPackage("Renamed").Error?.Code);
    }

    [Fact]
    public void FindPackage_ReturnsErrorWithoutPackage()
    {
        var error = FindPackage("Sales").Error;

        Assert.Equal("manage-dates/workspace-package-not-found", error?.Code);
        Assert.Equal(Path.Combine(_folder.Path, "Sales", "dist"), error?.Detail);
    }

    private Result<string> FindPackage(string workspaceName)
    {
        return DateTemplateWorkspace.FindPackage(Path.Combine(_folder.Path, "Sales"), workspaceName);
    }
}
