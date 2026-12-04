using System;
using System.Globalization;

namespace Bravo.Core.Hosting;

/// <summary>
/// Provides information about the running application, such as the type of build, its version, and its
/// directories.
/// </summary>
/// <remarks>
/// The values don't change while the application is running. The members that also exist on
/// <c>Microsoft.Extensions.Hosting.IHostEnvironment</c> have the same values as the host environment.
/// </remarks>
public sealed class BravoHostEnvironment
{
    /// <summary>
    /// The short application name, used in messages.
    /// </summary>
    public const string ApplicationName = "Bravo";

    /// <summary>
    /// The full product name, used in window titles.
    /// </summary>
    public const string ProductName = "Bravo for Power BI";

    private const string Development = "Development";

    // The release identifier must never change. An instance can find a running instance of a different version
    // only if both use the same identifier.
    private const string ReleaseApplicationId = "Bravo.BEA7871EE59F4086A72C06950412689B";
    private const string DevelopmentApplicationId = "Bravo.Development.3D8293D0F27C4574B1CA1D86AF3FF096";

    /// <summary>
    /// Gets the name of the environment, which is <c>Development</c> for a development build and
    /// <c>Production</c> for a release build.
    /// </summary>
    public required string EnvironmentName { get; init; }

    /// <summary>
    /// Gets the version displayed to the user, such as <c>1.1.0</c> or <c>1.1.0-beta.1</c>.
    /// </summary>
    public required string ApplicationVersion { get; init; }

    /// <summary>
    /// Gets the four-part file version of the build. The MSI package and the update feed use the same version.
    /// </summary>
    public Version FileVersion { get; init; } = new(0, 0, 0, 0);

    /// <summary>
    /// Gets a value that indicates whether the build includes the .NET runtime.
    /// </summary>
    public bool IsSelfContained { get; init; }

    /// <summary>
    /// Gets the absolute path to the directory that contains the application files.
    /// </summary>
    public required string ContentRootPath { get; init; }

    /// <summary>
    /// Gets the path to the directory in which the application stores user data, such as the settings file and
    /// the log files.
    /// </summary>
    public required string AppDataDirectory { get; init; }

    /// <summary>
    /// Gets the culture of the current Windows user, which is the regional format selected in Windows.
    /// </summary>
    public CultureInfo Culture { get; init; } = CultureInfo.CurrentCulture;

    /// <summary>
    /// Gets the identifier that instances of the same type of build use to find each other.
    /// </summary>
    /// <remarks>
    /// A development build has its own identifier so that it can run side by side with the installed application.
    /// </remarks>
    public string ApplicationId => IsDevelopment() ? DevelopmentApplicationId : ReleaseApplicationId;

    /// <summary>
    /// Determines whether this is a development build, that is, a build not produced by the release pipeline.
    /// </summary>
    public bool IsDevelopment()
    {
        return string.Equals(EnvironmentName, Development, StringComparison.OrdinalIgnoreCase);
    }
}
