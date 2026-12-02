using Bravo.Core.Application;

namespace Bravo.Api.Application;

// Public, like every type that the API sends or receives: validation and the OpenAPI descriptions are generated
// only for public types.
/// <summary>
/// The running application: its version, the culture of the Windows user and the kind of build. The values do not
/// change while the application runs.
/// </summary>
public sealed record ApplicationDetails
{
    /// <summary>
    /// The version of the application in the form shown to the user, such as <c>1.1.0</c> or
    /// <c>1.1.0-beta.1</c>.
    /// </summary>
    public required string Version { get; init; }

    /// <summary>
    /// The culture of the Windows user.
    /// </summary>
    public required ApplicationCulture Culture { get; init; }

    /// <summary>
    /// <see langword="true"/> for a development build, <see langword="false"/> for a build that the release pipeline produced.
    /// </summary>
    public required bool IsDevelopmentBuild { get; init; }

    internal static ApplicationDetails FromInfo(ApplicationInfo info)
    {
        return new ApplicationDetails
        {
            Version = info.Version,
            Culture = new ApplicationCulture
            {
                IetfLanguageTag = info.Culture.IetfLanguageTag,
                TwoLetterISOLanguageName = info.Culture.TwoLetterISOLanguageName,
            },
            IsDevelopmentBuild = info.IsDevelopmentBuild,
        };
    }
}
