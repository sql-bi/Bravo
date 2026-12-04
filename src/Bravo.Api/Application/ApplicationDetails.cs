using Bravo.Core.Hosting;

namespace Bravo.Api.Application;

/// <summary>
/// Information about the running application: its version, the culture of the Windows user, and whether it's a
/// development build. The values don't change while the application is running.
/// </summary>
public sealed record ApplicationDetails
{
    /// <summary>
    /// The application version as displayed to the user, such as <c>1.1.0</c> or <c>1.1.0-beta.1</c>.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The culture of the Windows user.
    /// </summary>
    public required ApplicationCulture Culture { get; init; }

    /// <summary>
    /// <see langword="true"/> if this is a development build; <see langword="false"/> if the release pipeline
    /// produced the build.
    /// </summary>
    public required bool IsDevelopmentBuild { get; init; }

    internal static ApplicationDetails FromEnvironment(BravoHostEnvironment environment)
    {
        return new ApplicationDetails
        {
            Version = environment.ApplicationVersion,
            Culture = new ApplicationCulture
            {
                IetfLanguageTag = environment.Culture.IetfLanguageTag,
                TwoLetterISOLanguageName = environment.Culture.TwoLetterISOLanguageName,
            },
            IsDevelopmentBuild = environment.IsDevelopment(),
        };
    }
}
