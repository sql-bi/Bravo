# Installer custom actions

The MSI packages run custom actions from `Bravo.Setup`, a library that targets .NET Framework 4.6.2. The custom
actions register the application as a Power BI Desktop external tool, send the installer's telemetry events, and
delete the user's data directory when the application is uninstalled.

The library uses the Deployment Tools Foundation (DTF) of the WiX Toolset. The `WixToolset.Dtf.CustomAction`
package packs the library, its dependencies, and `CustomAction.config` with the native DTF host into
`Bravo.Setup.CA.dll` ([DTF documentation](https://docs.firegiant.com/wix/tools/dtf/)), and a package stores that
file in its Binary table. DTF runs each custom action in a separate `rundll32.exe` process, so the library is
never loaded into the Windows Installer process
([source](https://github.com/wixtoolset/wix/blob/v5.0.2/src/dtf/SfxCA/SfxCA.cpp)).

The [MSI packages](installer.md#custom-actions) call the library. The entry points, their custom action data, and
the way the packages run them, which this document describes, are the contract between the library and the
packages.

## How it works

A package calls an entry point of `CustomActions` by name. Each entry point reads its custom action data and calls
one of the other types.

| Type | Project | Description |
| --- | --- | --- |
| `CustomActions` | `Bravo.Setup` | The entry points that the packages call |
| `ExternalToolRegistration` | `Bravo.Setup` | Writes and deletes the Power BI Desktop external tool registration file |
| `InstallationTelemetry` | `Bravo.Setup` | Sends the `Install` and `Uninstall` telemetry events |
| `AppDataDirectory` | `Bravo.Setup` | Deletes the user's application data directory |
| `TelemetryIdentity` | `Bravo.Core` | Computes the user ID and the computer name hash. `Bravo.Setup` compiles the file, because it can't reference a project that targets .NET |

### Entry points

| Entry point | Custom action data | What it does |
| --- | --- | --- |
| `RegisterExternalTool` | `<registration file path>\|<Bravo.exe path>` | Writes the registration file |
| `UnregisterExternalTool` | `<registration file path>` | Deletes the registration file. It's the rollback custom action of `RegisterExternalTool` |
| `ReportInstall`, `ReportUninstall` | `Scope=<scope>;ProductVersion=<version>;ProductBuild=<file version>;TelemetryEnabled=<choice>` | Sends the event |
| `RemoveUserData` | `<local application data folder>` | Deletes the data directory |

The packages call the entry points by name, so the names and the formats of their custom action data never
change. The packages run every custom action from the installation script, where the only property that carries
the package's values is `CustomActionData`
([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/obtaining-context-information-for-deferred-execution-custom-actions)).
The library reads no registry value and finds no folder itself, so every path comes from the package. Paths are
separated by a vertical bar rather than written in the `key=value;key=value` format that DTF parses, because a
Windows path can contain a semicolon but not a vertical bar.

An entry point catches no exception. DTF writes an unhandled exception and its stack trace to the Windows
Installer log and fails the custom action. The packages set `Return="ignore"` on every custom action, so Windows
Installer ignores the result
([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/custom-action-return-processing-options)), and a
custom action that fails never fails an installation or an uninstall. Windows Installer formats a logged message,
so text in square brackets, such as `[name]` in a path, is taken for a property reference and is missing from the
logged exception ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/formatted)).

### Runtime

The library targets .NET Framework, which is part of Windows, because a framework-dependent package doesn't
install the .NET runtime that the application uses. .NET Framework 4.6.2 is the version included in Windows 10
version 1607 and Windows Server 2016, the oldest Windows versions that the packages install on
([Microsoft Learn](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server)). The library is C#
7.3, the default language version for .NET Framework, and so are the files that it compiles from `Bravo.Core`.

DTF reads `CustomAction.config` to choose the CLR, and it's the configuration file of the application domain that
runs a custom action:

- `supportedRuntime` with `useLegacyV2RuntimeActivationPolicy` loads CLR 4. Without them, the DTF host can't load
  CLR 4, and every custom action fails
  ([Microsoft Learn](https://learn.microsoft.com/dotnet/framework/configure-apps/file-schema/startup/startup-element)).
- `defaultProxy` sends requests through the system proxy with the Windows credentials of the process.
- `servicePointManager expect100Continue="false"` sends a request body together with its headers.

A custom action has no binding redirects, because nothing generates them into `CustomAction.config`. A comment in
the project file lists the assembly versions that this affects today.

### External tool registration

Power BI Desktop loads the `*.pbitool.json` files in `%CommonProgramFiles(x86)%\Microsoft Shared\Power BI
Desktop\External Tools` when it starts, and shows a button for each tool on its External Tools ribbon
([Microsoft Learn](https://learn.microsoft.com/power-bi/transform-model/desktop-external-tools-register)). Only
an administrator can write to that folder, and Microsoft documents no per-user location, so only the per-machine
package registers the application. The file is `bravo.pbitool.json`:

| Member | Value |
| --- | --- |
| `version` | `1.0` |
| `name` | `Bravo`, the caption of the button |
| `description` | `Bravo for Power BI`, the tooltip of the button |
| `path` | The full path of the installed `Bravo.exe` |
| `arguments` | `--server="%server%" --database="%database%"`. Power BI Desktop replaces `%server%` with the server name and port of its local Analysis Services instance, and `%database%` with the database name of the model. The application reads the two options ([application host](application-host.md#command-line)) |
| `iconData` | `image/png;base64,` followed by the application icon, an ICO file, in Base64 |

Installed versions register the tool with the same file name, name, and arguments, so these never change.

`RegisterExternalTool` creates the folder if it doesn't exist and replaces an existing file. The file is indented
and UTF-8 without a byte order mark. `DataContractJsonSerializer`, which is part of .NET Framework, writes it and
escapes a slash as `\/`, which is valid JSON.

`UnregisterExternalTool` deletes the file if it exists and keeps the folder, because other tools register there.
It doesn't check which executable the file registers. As the rollback of `RegisterExternalTool`, it runs after
`RegisterExternalTool` has replaced any file at that path.

### Installation telemetry

`ReportInstall` and `ReportUninstall` send an event named `Install` or `Uninstall`. The event has the same user
ID, computer name hash, operating system, and version tags as the application's telemetry
([telemetry](telemetry.md#what-the-host-sends)), a new session ID, and exactly these custom properties:

| Property | Value |
| --- | --- |
| `InstallScope` | The `Scope` value of the custom action data: `perMachine` or `perUser` |
| `ProductName` | `Bravo` |
| `Version` | The `ProductVersion` value: the semantic version of the build |
| `Build` | The `ProductBuild` value: the file version of `Bravo.exe` |

Every released version sends the events with these names, tags, and properties, so that queries can count the
installations of all versions together.

The event is sent only if `TelemetryEnabled` is `1`, which is the choice that the installing user made in the
installer. The `TelemetryEnabled` policy applies to the application, not to the installer. The library reads all
four keys before it decides whether to send the event, so a key that the package and the library name differently
fails the custom action even when nothing is sent.

Only a release build of the library contains the connection string. It comes from `src/Telemetry.props`, the same
file that the application uses ([telemetry](telemetry.md#connection-string)), and a development build sends no
event.

The library doesn't use `TelemetryConfiguration.CreateDefault()`, which reads a configuration file and environment
variables. It sends the event with `InMemoryChannel`, which writes nothing to disk, and waits at most 5 seconds,
so that a slow network doesn't delay the installation. The library flushes the channel on a thread pool thread and
stops waiting after the timeout, whatever the SDK and the system proxy do, including a proxy auto-configuration
(PAC) script that runs before the request. An event that isn't sent by then is lost, and a network error isn't
thrown. When the entry point returns, DTF unloads the application domain of the custom action, which aborts a send
that is still running.

DTF sets no target framework for the application domain of a custom action, so the domain can get the defaults of
.NET Framework 4.0, which don't include TLS 1.2
([source](https://github.com/microsoft/referencesource/blob/main/mscorlib/system/AppContext/AppContextDefaultValues.cs)).
The library adds TLS 1.2 to `ServicePointManager.SecurityProtocol`, unless the value is `SystemDefault`, which
lets Windows choose ([Microsoft Learn](https://learn.microsoft.com/dotnet/framework/network-programming/tls)).

### Data directory

`RemoveUserData` deletes the `Bravo` directory in the local application data folder that the package passes,
which is the data directory of a release build ([application host](application-host.md#build-types)). The name is
a constant of the library, so the custom action never deletes a directory with another name, such as the
`Bravo.Development` directory of a development build. The path must be fully qualified, because an empty or
relative path would be resolved against the current directory. If a file in the directory is in use, the custom
action fails, and the files that it couldn't delete stay.

## Rules

- Never rename an entry point or change the format of its custom action data. The packages call them by name.
- Never change the registration file name or its `name` and `arguments` members, the event names, tags, and
  properties, or the data directory name. Installed versions and telemetry queries depend on them.
- Don't catch exceptions in an entry point. DTF logs them, and the packages ignore the failure.
- Take every path from the custom action data. Don't read the registry or find a folder in the library.
- Read every key of the custom action data before deciding whether to send an event, and send it only when
  `TelemetryEnabled` is `1`.
- Don't use `TelemetryConfiguration.CreateDefault()`, and don't dispose the channel. `InMemoryChannel.Dispose()`
  flushes again and would block on a send that is still running after the timeout.
- Keep the connection string in `src/Telemetry.props` only ([telemetry](telemetry.md#rules)).
- Keep the library and the files that it compiles from `Bravo.Core` buildable as C# 7.3 for .NET Framework 4.6.2.
- After a package update, check the versions of the assemblies that the library loads, because a custom action
  has no binding redirects.

## Tests

`Bravo.Setup.Tests` targets .NET Framework 4.7.2, the oldest version that xUnit v3 supports, and runs on the .NET
Framework that is installed, with `CustomAction.config` as its configuration file, so a malformed file fails every
test. No test writes outside the user's temporary directory or reads the registry. Building the two projects needs
the .NET Framework 4.6.2 and 4.7.2 developer packs. The build doesn't fall back to the reference assemblies
package, so the lock files don't depend on the machine.

- `ExternalToolRegistrationTests` writes the registration file in a temporary directory and fails if the name,
  the arguments, or the icon changes.
- `InstallationTelemetryTests` sends the events to `TestIngestion`, which listens on the loopback address, and
  checks the request body. `GetConnectionString_DevelopmentBuild_ReturnsNull` fails if the library that the tests
  run contains the connection string.
- `AppDataDirectoryTests` uses a temporary directory as the local application data folder.
- `TelemetryIdentityTests` runs again on .NET Framework, where `TelemetryIdentity` computes the hashes with
  different code.

No unit test calls an entry point, because an entry point needs a Windows Installer session. The package tests
run every entry point except `UnregisterExternalTool`, which runs only when an installation is rolled back, in
real installations on a CI runner, with the installer's telemetry turned off, so no test sends an event
([installer](installer.md#tests)). In a test process `ServicePointManager.SecurityProtocol` is
`SystemDefault`, so no test adds TLS 1.2. The package build fails if the release build of the library doesn't have
the `BravoTelemetryConnectionString` assembly metadata.
