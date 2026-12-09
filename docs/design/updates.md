# Updates

The host tells the web UI whether a newer release of Bravo exists. It reads a small JSON document, the update
feed, compares the release that the feed describes with the running application, and returns the URL of the
release file for this copy of the application: the right MSI package or ZIP archive. The application doesn't
download or install the release. The web UI opens the URL in the default browser, and the user runs the file.

The update check is a typed client of `IHttpClientFactory`
([Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory#typed-clients)), so the
request goes through the application's proxy like every other request. The names follow
`HealthCheckService.CheckHealthAsync` in ASP.NET Core and `ProductRelease` in the .NET release metadata library
([source](https://github.com/dotnet/deployment-tools/tree/main/src/Microsoft.Deployment.DotNet.Releases/src)).

## How it works

`BravoApplicationBuilder` calls `AddUpdates()`. `GET /releases/latest` calls
`UpdateCheckService.CheckForUpdateAsync`, which does the following:

1. If the `UpdateCheckEnabled` policy is 0, it throws a `BravoException` with the `UpdateCheckDisabled` code and
   sends no request.
2. If the application has no update feed, it throws a `BravoException` with the `UpdateCheckFailed` code.
3. It downloads the update feed and parses it into a `ProductRelease`.
4. It gets the URL of the release file for this copy of the application from the installation context that
   `IInstallationReader` returns and from whether the build includes the .NET runtime.
5. It compares the version of the release with the file version of the running application. If the release is
   newer, it plays the Default Beep sound.

The route returns the result as a `LatestRelease`, with at most three components of the version, such as `1.1.0`.
The fourth component only distinguishes the builds of a version, and the user never sees it.

| Type | Project | Description |
| --- | --- | --- |
| `UpdateCheckService` | `Bravo.Core` | Reads the update feed and compares the release with the running application |
| `UpdateCheckOptions` | `Bravo.Core` | The URL of the update feed |
| `ProductRelease` | `Bravo.Core` | The release that the update feed describes. Parses the feed and derives the URL of each release file |
| `UpdateCheckResult` | `Bravo.Core` | The version of the release, whether it's newer, and the URLs of the release file and the release notes |
| `ISystemBeep`, `SystemBeep` | `Bravo.Core`, `Bravo.Platform.Windows` | Plays the Default Beep sound |
| `UpdatesServiceCollectionExtensions` | `Bravo.Desktop` | `AddUpdates` |
| `ReleasesEndpoints`, `LatestRelease` | `Bravo.Api` | `GET /releases/latest` |

### Update feed

The update feed is `https://bravorelease.blob.core.windows.net/bravo-public/currentversion.json`. A release
build reads it. A development build reads only the feed that `--dev-update-feed` specifies, and it has no
update feed without that option.

The feed is a JSON object with three string members:

| Member | Value |
| --- | --- |
| `version` | The four-part file version of the release, such as `1.1.0.188` |
| `download` | The URL of the per-machine MSI package that includes the .NET runtime |
| `changelog` | The URL of the release notes |

Every installed version reads this URL and these members, so the feed must stay readable by installed versions.
The URL, the member names, and their JSON types never change. The host ignores other members, so a release can
add one. `version` can have two to four components. `download` and `changelog` must be URLs on one of the
application's trusted sites, because the web UI opens them in the default browser, which opens only those
sites ([main window](main-window.md)).

The feed can be UTF-8 or UTF-16. The host decodes it with the charset of the `Content-Type` header or, if the
header has none, with the encoding that the byte order mark indicates, or as UTF-8 if there's no byte order mark
([source](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Net.Http/src/System/Net/Http/HttpContent.cs)).

The release workflow writes the feed of each stable release with `New-UpdateFeed` in `release/Release.psm1`, as
UTF-8 without a byte order mark. `Confirm-UpdateFeed` then reads it as installed versions do, and fails the run if
they couldn't use it: for example, if its version isn't higher than every 1.0 file version, or if a file that they
would request isn't in the release. It doesn't check that the version is higher than that of the previous release.

The request has a `nocache` query parameter whose value is the current Unix time in seconds, so that no cache
between the application and the storage account returns a feed that a release has since replaced.

The application doesn't read the GitHub releases through the GitHub REST API. The API allows 60 unauthenticated
requests per hour from one IP address
([GitHub Docs](https://docs.github.com/rest/using-the-rest-api/rate-limits-for-the-rest-api)), and all the
users behind one proxy server share that limit.

### Release files

Each release publishes six files. `ProductRelease.GetFileAddress` derives the name of the file for a copy of the
application from the file name in `download`, in the same directory, so the feed has only one URL:

| Copy | File, for `download` = `Bravo.1.1.0.x64.msi` |
| --- | --- |
| Per-machine installation with the .NET runtime | `Bravo.1.1.0.x64.msi` |
| Per-user installation with the .NET runtime | `Bravo.1.1.0.x64-userinstaller.msi` |
| No installation, with the .NET runtime | `Bravo.1.1.0.x64-portable.zip` |
| Per-machine installation without the .NET runtime | `Bravo.1.1.0.x64-frameworkdependent.msi` |
| Per-user installation without the .NET runtime | `Bravo.1.1.0.x64-frameworkdependent-userinstaller.msi` |
| No installation, without the .NET runtime | `Bravo.1.1.0.x64-frameworkdependent-portable.zip` |

The installation context is the one that the MSI package recorded in the registry for the application directory
([application host](application-host.md)). A copy that no MSI package installed, such as a copy extracted
from a ZIP archive or build output, gets the ZIP archive.

### Versions

The host compares all four components of the release version with `BravoHostEnvironment.FileVersion`
([Microsoft Learn](https://learn.microsoft.com/dotnet/api/system.version.compareto)). A preview build of a
version, such as `1.1.0.187`, is therefore older than the release of that version, `1.1.0.188`, and is offered
the release. For this to work, every release must have a higher file version than every earlier release,
including its own previews.

### Errors

| Error code | Cause |
| --- | --- |
| `UpdateCheckDisabled` | The `UpdateCheckEnabled` policy disables the check. The host sends no request |
| `UpdateCheckFailed` | The application has no update feed, the response status isn't a success code, the request failed for a cause without its own code, the charset isn't a known encoding, or the feed isn't valid |
| `ProxyAuthenticationRequired`, `ProxyConnectionRefused`, `ServerUnreachable`, `SecureConnectionFailed` | The request didn't reach the server ([network and proxy](network-and-proxy.md#network-error-codes)). `ServerUnreachable` also means that the server didn't respond within the client's default timeout of 100 seconds |

### Policy and user setting

The `UpdateCheckEnabled` user setting determines only whether the web UI checks for a newer release when it
starts. The user can still check from the options dialog, so the host ignores the setting. The
`UpdateCheckEnabled` policy, if it's configured, takes the place of the setting in the web UI, and a policy of
0 also blocks every check in the host ([settings and policies](settings-and-policies.md)).

### System sound

When a check finds a newer release, `SystemBeep` calls `MessageBeep` with `MB_OK`, which plays the Default Beep
sound of the user's sound scheme, as `System.Media.SystemSounds.Beep` does
([Microsoft Learn](https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-messagebeep)). The call
returns at once and plays the sound asynchronously. The sound plays for every check that finds a newer
release, both at startup and from the options dialog, and only after the check has its whole result.

## Rules

- Never change the update feed URL, the names or JSON types of the three feed members, or the six file name
  suffixes. Installed versions read them.
- Give every release a higher four-part file version than every earlier release, including its previews, and
  write that version to the feed.
- Read the update feed only in `UpdateCheckService`, with the client that `IHttpClientFactory` creates for it.
  Don't configure a primary handler for that client.
- Don't capture `UpdateCheckService` in a singleton. A typed client is transient
  ([Microsoft Learn](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory#avoid-typed-clients-in-singleton-services)).
- Don't send a request when the `UpdateCheckEnabled` policy disables the check.
- Never let a development build or a test read the update feed of the releases.
- Accept from the feed only URLs on a trusted site.
- Make `Confirm-UpdateFeed` reject every feed that `ProductRelease` rejects, so that a release can't publish a feed
  that the application can't read.

## Tests

No test reads the update feed of the releases or sends a request outside the machine.

- `UpdateCheckServiceTests` in `tests/Bravo.Core.Tests/Updates` sends to `TestUpdateFeed`, a message handler
  that responds in the test process. `ProductReleaseTests` fails if a feed member or a release file name
  changes.
- `TestApi` registers the real `UpdateCheckService` with `TestUpdateFeed` as its handler, and substitutes for the
  installation reader and the system sound. No test plays the sound.
- `CreateBuilder_ReleaseBuild_ReadsTheUpdateFeedOfTheReleases` fails if the feed URL changes. It reads the
  options of a release builder without building it.
- `BravoProcessNetworkTests` reads the feed through `Bravo.exe` with `--dev-update-feed` set to a host name that
  only the loopback `TestProxy` responds for. It tests the system proxy of .NET
  ([network and proxy](network-and-proxy.md#tests)).
- `release/tests/Test-Release.ps1` fails if the release scripts change a feed member or a release file name, or
  accept a feed that installed versions can't use. The release workflow runs it before it builds.
