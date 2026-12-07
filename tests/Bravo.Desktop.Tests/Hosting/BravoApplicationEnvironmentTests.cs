using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using Bravo.Core.Hosting;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

public sealed class BravoApplicationEnvironmentTests
{
    private static readonly string s_localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    [Fact]
    public void CreateEnvironment_ReleaseBuild_StoresDataInBravoUnderLocalAppData()
    {
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Production };

        var environment = BravoApplication.CreateEnvironment(options);

        Assert.False(environment.IsDevelopment());
        Assert.Equal(Path.Combine(s_localAppData, "Bravo"), environment.AppDataDirectory);
    }

    [Fact]
    public void CreateEnvironment_DevelopmentBuild_StoresDataInADirectoryOfItsOwn()
    {
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Development };

        var environment = BravoApplication.CreateEnvironment(options);

        Assert.True(environment.IsDevelopment());
        Assert.Equal(Path.Combine(s_localAppData, "Bravo.Development"), environment.AppDataDirectory);
    }

    [Fact]
    public void CreateEnvironment_DevelopmentBuildGivenADataDirectory_StoresDataThere()
    {
        var options = new BravoApplicationOptions
        {
            EnvironmentName = Environments.Development,
            AppDataDirectory = @"C:\Tests\data",
        };

        var environment = BravoApplication.CreateEnvironment(options);

        Assert.Equal(@"C:\Tests\data", environment.AppDataDirectory);
    }

    [Fact]
    public void CreateEnvironment_AnyBuild_HasTheDirectoryOfTheExecutableAsContentRoot()
    {
        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions());

        Assert.Equal(AppContext.BaseDirectory, environment.ContentRootPath);
    }

    [Theory]
    [InlineData("1.1.0")]
    [InlineData("1.1.0-beta.1")]
    [InlineData("1.1.0-beta.1.g7a173c94d1")]
    public void CreateEnvironment_VersionMetadata_IsTheApplicationVersion(string version)
    {
        var assembly = DefineAssembly(version);

        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions(), assembly);

        Assert.Equal(version, environment.ApplicationVersion);
    }

    [Fact]
    public void CreateEnvironment_AssemblyWithoutVersionMetadata_HasVersionZero()
    {
        var assembly = DefineAssembly(version: null);

        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions(), assembly);

        Assert.Equal("0.0.0", environment.ApplicationVersion);
    }

    // The informational version of a build has four numbers, but the version shown to the user has three.
    [Fact]
    public void CreateEnvironment_ApplicationAssembly_HasTheSemanticVersionOfTheBuild()
    {
        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions());

        Assert.Matches(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$", environment.ApplicationVersion);
    }

    [Fact]
    public void CreateEnvironment_FileVersionAttribute_IsTheFileVersion()
    {
        var assembly = DefineAssembly("1.1.0");
        SetFileVersion(assembly, "1.1.0.188");

        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions(), assembly);

        Assert.Equal(new Version(1, 1, 0, 188), environment.FileVersion);
    }

    [Fact]
    public void CreateEnvironment_AssemblyWithoutAFileVersion_HasFileVersionZero()
    {
        var assembly = DefineAssembly("1.1.0");

        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions(), assembly);

        Assert.Equal(new Version(0, 0, 0, 0), environment.FileVersion);
    }

    // The update check compares all four parts. The fourth part orders a preview build before its release.
    [Fact]
    public void CreateEnvironment_ApplicationAssembly_HasAFourPartFileVersion()
    {
        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions());

        Assert.True(environment.FileVersion.Revision >= 0);
        Assert.NotEqual(new Version(0, 0, 0, 0), environment.FileVersion);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData(null, false)]
    public void CreateEnvironment_SelfContainedMetadata_TellsWhetherTheBuildIncludesTheRuntime(
        string? selfContained,
        bool isSelfContained)
    {
        var assembly = DefineAssembly("1.1.0");
        if (selfContained is not null)
        {
            SetMetadata(assembly, BravoApplication.SelfContainedMetadataName, selfContained);
        }

        var environment = BravoApplication.CreateEnvironment(new BravoApplicationOptions(), assembly);

        Assert.Equal(isSelfContained, environment.IsSelfContained);
    }

    [Fact]
    public void GetAppInstanceKey_AnyEnvironment_StartsWithTheApplicationId()
    {
        var environment = CreateEnvironment(@"C:\Data\Bravo");

        var key = BravoApplication.GetAppInstanceKey(environment);

        Assert.StartsWith($"{environment.ApplicationId}.", key, StringComparison.Ordinal);
    }

    [Fact]
    public void GetAppInstanceKey_SameDirectoryInAnotherCaseAndWithASeparator_ReturnsTheSameKey()
    {
        var key = BravoApplication.GetAppInstanceKey(CreateEnvironment(@"C:\Data\Bravo"));

        Assert.Equal(key, BravoApplication.GetAppInstanceKey(CreateEnvironment(@"c:\data\BRAVO\")));
    }

    [Fact]
    public void GetAppInstanceKey_AnotherDirectory_ReturnsAnotherKey()
    {
        var key = BravoApplication.GetAppInstanceKey(CreateEnvironment(@"C:\Data\Bravo"));

        Assert.NotEqual(key, BravoApplication.GetAppInstanceKey(CreateEnvironment(@"C:\Data\Bravo.Tests")));
    }

    private static BravoHostEnvironment CreateEnvironment(string appDataDirectory)
    {
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Production, AppDataDirectory = appDataDirectory };

        return BravoApplication.CreateEnvironment(options);
    }

    // Defines a dynamic assembly with the metadata that a build writes so that the result doesn't depend on how
    // the application assembly was built for this test run.
    private static AssemblyBuilder DefineAssembly(string? version)
    {
        var name = new AssemblyName("Bravo.Tests.Environment");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
        if (version is not null)
        {
            SetMetadata(assembly, BravoApplication.VersionMetadataName, version);
        }

        return assembly;
    }

    private static void SetMetadata(AssemblyBuilder assembly, string name, string value)
    {
        var constructor = typeof(AssemblyMetadataAttribute).GetConstructor([typeof(string), typeof(string)])!;
        object[] arguments = [name, value];
        assembly.SetCustomAttribute(new CustomAttributeBuilder(constructor, arguments));
    }

    private static void SetFileVersion(AssemblyBuilder assembly, string fileVersion)
    {
        var constructor = typeof(AssemblyFileVersionAttribute).GetConstructor([typeof(string)])!;
        object[] arguments = [fileVersion];
        assembly.SetCustomAttribute(new CustomAttributeBuilder(constructor, arguments));
    }
}
