using System;
using Bravo.Core.Hosting;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.Hosting;

namespace Bravo.Desktop.Tests.Hosting;

/// <summary>
/// Creates the application the same way <c>Program.Main</c> does, as a development build that stores its data
/// in a directory owned by the test.
/// </summary>
internal static class TestHost
{
    public const string Version = "1.1.0";

    public static BravoHostEnvironment CreateEnvironment(TemporaryDirectory appData, string? environmentName = null)
    {
        return new BravoHostEnvironment
        {
            EnvironmentName = environmentName ?? Environments.Development,
            ApplicationVersion = Version,
            ContentRootPath = AppContext.BaseDirectory,
            AppDataDirectory = appData.Path,
        };
    }

    public static BravoApplicationBuilder CreateBuilder(TemporaryDirectory appData, BravoApplicationOptions? options = null)
    {
        options ??= new BravoApplicationOptions { EnvironmentName = Environments.Development };

        return BravoApplication.CreateBuilder(options, CreateEnvironment(appData));
    }

    /// <summary>
    /// Creates the builder of a release build. Don't build it in a test that runs on a developer machine. A
    /// release build writes its warnings to the Windows Event Log.
    /// </summary>
    public static BravoApplicationBuilder CreateReleaseBuilder(TemporaryDirectory appData)
    {
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Production };

        return BravoApplication.CreateBuilder(options, CreateEnvironment(appData, Environments.Production));
    }
}
