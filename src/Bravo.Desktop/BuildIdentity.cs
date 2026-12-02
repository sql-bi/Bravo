using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Bravo.Desktop;

// Program.Main reads the identity once and passes it on: no other code detects the kind of build in another way,
// such as #if DEBUG.
/// <summary>
/// Identifies the running build: a release build or a development build, and its versions.
/// </summary>
/// <remarks>
/// A release build is built with <c>-p:BravoReleaseBuild=true</c>, which only the build of the installer packages
/// passes (<c>installer/Stage.targets</c>). Every other build is a development build, including a Release
/// configuration built on a developer's machine. A development build has single-instance names and a data folder
/// of its own, so it runs next to the installed application.
/// </remarks>
internal sealed record BuildIdentity
{
    /// <summary>
    /// The name of the assembly metadata that marks a release build.
    /// </summary>
    /// <remarks>
    /// The project writes it with the value <c>true</c> when the <c>BravoReleaseBuild</c> build property is
    /// <c>true</c>.
    /// </remarks>
    public const string ReleaseBuildMetadataName = "BravoReleaseBuild";

    /// <summary>
    /// The name of the assembly metadata in which the build writes its semantic version, such as
    /// <c>1.1.0</c> or <c>1.1.0-beta.1</c>.
    /// </summary>
    public const string VersionMetadataName = "BravoVersion";

    /// <summary>
    /// The name of the assembly metadata that marks a self-contained build, one that includes the .NET runtime.
    /// </summary>
    /// <remarks>
    /// The project writes it with the value <c>true</c> when the <c>SelfContained</c> build property is
    /// <c>true</c>.
    /// </remarks>
    public const string SelfContainedMetadataName = "BravoSelfContained";

    private const string UnknownVersion = "0.0.0";

    private static readonly Version s_unknownFileVersion = new(0, 0, 0, 0);

    // Public contract: every release from 1.1.0 on keeps ReleaseApplicationId. The names of the single-instance
    // mutex and pipe start with it (InstanceNames), so a process of a later version finds a running instance of
    // an earlier one only while the identifier stays the same. A change to the hand-over messages increments
    // HandOverFrame.Version instead. 1.0.x uses another identifier: a 1.0.x instance and a 1.1.0 instance do not
    // detect each other.
    private const string ReleaseApplicationId = "Bravo.BEA7871EE59F4086A72C06950412689B";
    private const string DevelopmentApplicationId = "Bravo.Development.3D8293D0F27C4574B1CA1D86AF3FF096";

    private BuildIdentity(bool isDevelopmentBuild, string version)
    {
        IsDevelopmentBuild = isDevelopmentBuild;
        Version = version;
    }

    public bool IsDevelopmentBuild { get; }

    /// <summary>
    /// The version of the application as a user reads it, without the metadata of the build.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// The four-part file version of the build, from <see cref="AssemblyFileVersionAttribute"/>.
    /// </summary>
    /// <remarks>
    /// The update check compares it with the version in the update feed, and it is the version of the MSI package.
    /// </remarks>
    public Version FileVersion { get; init; } = s_unknownFileVersion;

    /// <summary>
    /// Whether the build is self-contained: it includes the .NET runtime and does not use the one installed on
    /// the computer.
    /// </summary>
    /// <remarks>
    /// The update check then offers a release file that includes the runtime too.
    /// </remarks>
    public bool IncludesRuntime { get; init; }

    /// <summary>
    /// The prefix of the names of the single-instance mutex and pipe.
    /// </summary>
    public string ApplicationId => IsDevelopmentBuild ? DevelopmentApplicationId : ReleaseApplicationId;

    /// <summary>
    /// The name of the data folder under <c>%LOCALAPPDATA%</c>.
    /// </summary>
    public string DataFolderName => IsDevelopmentBuild ? "Bravo.Development" : "Bravo";

    /// <summary>
    /// Returns the title of the main window.
    /// </summary>
    /// <remarks>
    /// It ends with <c>[development build]</c> in a development build, so that a user can tell its window from the
    /// window of the installed application. <paramref name="versionHidden"/> is the choice of the user that
    /// <c>IWindowTitleSettings</c> reads.
    /// </remarks>
    public string GetWindowTitle(bool versionHidden)
    {
        var title = versionHidden ? Product.Name : $"{Product.Name} - v{Version}";
        return IsDevelopmentBuild ? $"{title} [development build]" : title;
    }

    public static BuildIdentity Release(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        return new BuildIdentity(isDevelopmentBuild: false, version);
    }

    public static BuildIdentity Development(string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(version);

        return new BuildIdentity(isDevelopmentBuild: true, version);
    }

    /// <summary>
    /// Reads the identity from the assembly metadata that <c>Bravo.Desktop.csproj</c> writes.
    /// </summary>
    /// <remarks>
    /// An assembly without the <see cref="ReleaseBuildMetadataName"/> metadata is a development build.
    /// </remarks>
    public static BuildIdentity FromAssembly(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var metadata = assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ToList();
        var version = metadata.Find(entry => entry.Key == VersionMetadataName)?.Value;
        if (string.IsNullOrWhiteSpace(version))
        {
            // Bravo.Desktop.csproj writes the version in every build. Only an assembly that this project did not
            // build, such as one that a test creates, has none.
            version = UnknownVersion;
        }

        var identity = HasMark(metadata, ReleaseBuildMetadataName) ? Release(version) : Development(version);

        return identity with
        {
            FileVersion = ReadFileVersion(assembly),
            IncludesRuntime = HasMark(metadata, SelfContainedMetadataName),
        };
    }

    private static bool HasMark(List<AssemblyMetadataAttribute> metadata, string name)
    {
        return metadata.Exists(entry => entry.Key == name
            && string.Equals(entry.Value, bool.TrueString, StringComparison.OrdinalIgnoreCase));
    }

    private static Version ReadFileVersion(Assembly assembly)
    {
        var value = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;

        return System.Version.TryParse(value, out var fileVersion) ? fileVersion : s_unknownFileVersion;
    }
}
