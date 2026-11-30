# Installer

Four Windows Installer packages, built with WiX, install the application
([ADR 0020](../decisions/0020-windows-installer-packages-built-with-wix-which-run-a-program-of-the-host.md)).

**Packages.**

| File | Installs | .NET runtime |
| --- | --- | --- |
| `Bravo.<version>.x64.msi` | Per machine | Carried by the package |
| `Bravo.<version>.x64-frameworkdependent.msi` | Per machine | The one that is installed |
| `Bravo.<version>.x64-userinstaller.msi` | Per user | Carried by the package |
| `Bravo.<version>.x64-frameworkdependent-userinstaller.msi` | Per user | The one that is installed |

- The names are the ones of 1.0.x: an installed 1.0.x asks for its update by a file name that it builds
  itself, for its own context and runtime.
- The four have the UpgradeCode of 1.0.x, and a new product code at every build. The version of the product
  is the version of the file of `Bravo.exe`. Windows Installer compares its first three numbers, which stay
  above the ones of 1.0.x: 1.0.14 is 1.0.9805.
- The product is `Bravo for Power BI`, and `Bravo for Power BI (User)` in the packages per user.
- A package installs on Windows 10 version 1607, on Windows Server 2016 and on what came after them, build
  14393: the oldest Windows that both .NET 10 and the WebView2 runtime support. It is its one condition: no
  package looks for the .NET runtime or for the WebView2 runtime, and none installs them.
- A package that uses the installed runtime needs the .NET Desktop Runtime and the ASP.NET Core Runtime,
  version 10: without them the application does not start.
- The packages are for x64 only.

**What a package installs.**

| | Per machine | Per user |
| --- | --- | --- |
| Folder | `%ProgramFiles%\SQLBI\Bravo` | `%LOCALAPPDATA%\Programs\SQLBI\Bravo` |
| Registry key | `HKLM\Software\SQLBI\Bravo` | `HKCU\Software\SQLBI\Bravo` |
| Shortcuts | On the desktop and in the Start menu of every user | Of the user |
| External tool of Power BI Desktop | Registered | Not registered: the folder needs administrator rights |
| Rights that the installation asks for | Administrator | None |

- The files are the application published for `win-x64` with the identity of a release build,
  `wwwroot`: the static files of the page with the release bundle, and `policies`: the templates of the
  policies, for administrators ([policies](policies.md)).
- Three things of a publish are left out, because nothing reads them when the application runs: the
  documentation files of the assemblies, the texts of System.CommandLine in other languages, so that an
  error of the command line is in English, and the second copy of the loader of WebView2, under `runtimes`:
  the process loads the one beside the executable.
- The symbols of the four assemblies of the host are installed, as 1.0.x installs them: the trace of an
  error names its lines.
- The registry values are the ones of 1.0.x: `installFolder`, by which the application tells how it was
  installed, and the four choices of who installs, each `1` or empty.

**Choices.** The public properties are the ones of 1.0.x, and a command line that 1.0.x understands has the
same effect.

| Property | What it chooses |
| --- | --- |
| `INSTALLFOLDER` | The folder of the application |
| `DESKTOPSHORTCUTENABLED` | A shortcut on the desktop |
| `PROGRAMMENUSHORTCUTENABLED` | A shortcut in the Start menu |
| `INSTALLERTELEMETRYENABLED` | The telemetry of the installer: the two events |
| `APPLICATIONTELEMETRYENABLED` | The telemetry of the application, as its first setting |
| `TELEMETRYUSERID` | Nothing: it is accepted and not read, as in 1.0.x |

- For the four choices, `1` is yes and any other value is no. Without a value, a first installation says
  yes; an upgrade and a removal read what the installed package wrote in the registry.
- With its dialogs, a package shows the licence, asks for the folder and the two shortcuts, then for the two
  choices on telemetry, and at the end offers to start the application.

**Upgrade.** A package replaces an installed package of its own context whose version is lower or the same:
the installed one is removed with all its files, then the new one is installed. So 1.1.0 installs over
1.0.14 with no manual uninstall, in the folder and with the choices of 1.0.14, and the data folder of the
user is not touched.

- A package never replaces an installation of the other context: it installs beside it, and Windows lists
  two products.
- A package of a lower version is refused, with a message.
- Windows Installer compares three numbers, and every build of 1.1.0 has the same three: the release of a
  version replaces a preview of it, and a preview installed over the release replaces it as well.
- Where Windows no longer has its copy of the installed package, the upgrade asks for that file
  ([issue 705](https://github.com/sql-bi/Bravo/issues/705)).

**What a package runs.** A package has no code of its own. What its tables cannot do, it asks of
`Bravo.Setup.CA.dll`, a custom action library of the host on .NET Framework, as 1.0.x, that the package
carries in itself and does not install
([ADR 0029](../decisions/0029-the-packages-run-a-custom-action-library-on-net-framework-which-writes-its-errors-in-the-log.md)):
it needs no .NET runtime, so that it runs where the application could not start, and it writes its errors in
the log of the installation.

| Action | Data | What it does |
| --- | --- | --- |
| `RegisterExternalTool` | The path of the file, the path of the executable | Writes the file that registers the application as an external tool of Power BI Desktop, with its folder when it is missing. A file that is there is replaced |
| `UnregisterExternalTool` | The path of the file | Removes that file, whatever it registers. The folder stays: other tools register in it |
| `ReportInstall`, `ReportUninstall` | `Scope`, `ProductVersion`, `ProductBuild`, `TelemetryEnabled` | Sends the event `Install` or `Uninstall`, when the value of `TelemetryEnabled` is `1` |
| `RemoveUserData` | The path of the folder of local application data | Removes the data folder of the application, `Bravo`, with everything in it, from the folder of local application data that it is given, and nothing else of that folder |

| When | Per machine | Per user |
| --- | --- | --- |
| An installation, also over an earlier version, after its files are copied | `RegisterExternalTool` | |
| An installation, also over an earlier version, that fails and is undone | `UnregisterExternalTool` | |
| An installation, also over an earlier version, at its end | `ReportInstall` | `ReportInstall` |
| A removal that is not part of an upgrade, at its end | `RemoveUserData`, `ReportUninstall` | `RemoveUserData`, `ReportUninstall` |

- An action reads its data from `CustomActionData`. The two events get `Key=value` pairs separated by
  semicolons, which DTF reads: their values are what the build wrote, and a choice. An action that takes paths
  gets the paths alone, with a vertical bar between two: no path of Windows holds one, while DTF cuts a value
  at a semicolon, which the name of a folder can hold.
- The library finds no folder by itself and reads nothing from the registry: the package passes every path,
  and a test passes folders of its own. One name is in the library and not in the package, the one of the
  data folder: no data makes the library remove another folder.
- The registration is the one of 1.0.x: the name `Bravo`, the arguments
  `--server="%server%" --database="%database%"`, the same icon, and the full path of the executable. Its
  description is `Bravo for Power BI`. The file is `bravo.pbitool.json`, in the folder that Power BI
  Desktop reads, under the 32-bit Common Files: the package writes there with the rights of the
  installation.
- A package removes the registration itself, as it removes its files: a row of its
  [`RemoveFile` table](https://learn.microsoft.com/windows/win32/msi/removefile-table) names the file, which
  no package installs, because it holds the path of the installed executable. Every removal takes the file
  away, whatever it registers, as the removal of 1.0.x does; a removal that fails and is undone puts it back.
  The removal that an upgrade starts with takes it away too, and the installation that follows writes it
  again. That installation is a transaction of its own: when it fails, neither version is left
  ([`MajorUpgrade`](https://docs.firegiant.com/wix/schema/wxs/majorupgrade/)), and the action that undoes the
  registration removes the file that it wrote.
- Every action loads the copy of the library that the package holds in itself, whoever it runs as: nothing
  that an installation or a removal runs is a file of a folder that somebody could have written in. Only the
  registration and its removal run with the rights of the installation. DTF runs an action in a process of
  its own, which ends with the action: nothing of the library stays in the process of Windows Installer.
- What cannot be taken back is done at the end of the script, where no step after it can fail: the event
  first, which may wait for the network, and the removal of the data of the user as the last step of all. A
  removal that fails before them and is undone leaves the data of the user as it was, and Windows Installer
  puts the registration back. A removal that is cancelled during its last step is undone without the data of
  the user ([ADR 0029](../decisions/0029-the-packages-run-a-custom-action-library-on-net-framework-which-writes-its-errors-in-the-log.md)).
- They are not
  [commit actions](https://learn.microsoft.com/windows/win32/msi/commit-custom-actions), which Windows
  Installer runs when a removal can no longer be cancelled: it runs none where rollback is disabled, by the
  property `DISABLEROLLBACK` or by the policy, so that each action would be in a package twice, once for
  each case.
- An event carries what 1.0.x sends with it: its name, the scope, the name, the version and the build of the
  product, the operating system, and an identifier of who installs, the SHA-256 of the names of the machine
  and of the account that the action runs as. It names nobody, and is computed as 1.0.x computes it, so
  that the counts of the two versions can be compared. In place of the name of the machine, which the SDK
  sends when it is given nothing, the role instance and the node name are its SHA-256, as in the events of
  the application: one file computes the identifiers for both. In the library the hash is the SHA-256 of
  Windows: the managed one, which .NET Framework gives an action,
  [throws](https://learn.microsoft.com/dotnet/framework/migration-guide/retargeting/4.8.x#managed-cryptography-classes-do-not-throw-a-cryptographyexception-in-fips-mode)
  on a machine that allows only FIPS algorithms. The operating system is `Environment.OSVersion`, as in
  1.0.x: the process of an action declares no version of Windows in its manifest, and gets
  [Windows 8](https://learn.microsoft.com/windows/win32/sysinfo/operating-system-version), 6.2.9200, on any
  later one. The events of the application carry the version that runs. A package reports, and removes the
  data of the user, as the account that installs or removes. Where a deployment tool installs in the system
  context, that account is the system: the identifier of an event is then one for the machine.
- The library of the packages sends an event to the resource of the application with the classic SDK of
  Application Insights, as the application does ([telemetry](telemetry.md)), once, through the proxy of the
  system with the Windows credentials of that account, and waits for it 5 seconds at most: an event that was
  not sent by then, or whose send failed in any way, is lost, and nothing is kept for later; the send never
  fails the action. The send adds TLS 1.2 to the protocols that .NET Framework gives an action, those of
  version 4.0, unless the machine lets the system choose. Only a package runs the library: its tests send to
  an endpoint on the loopback address.
- As in 1.0.x, the choice of who installs alone decides whether the events are sent: the policy
  `TelemetryEnabled` is for the application, and the text that administrators read speaks of it alone
  ([policies](policies.md)). A removal follows the choice of the installation, which the registry keeps,
  where 1.0.x sent the event `Uninstall` whatever was chosen.
- On a server of Remote Desktop, Windows Installer runs an action of a package per machine as the system
  unless the action is
  [TerminalServerAware](https://learn.microsoft.com/windows/win32/msi/using-windows-installer-with-a-terminal-server):
  the two events and the removal of the data are, so that there too an event counts who installs, and the
  data is removed with the rights of its user.
- An action succeeds when it was carried out, also when it found nothing to do. It fails when it throws, as
  for a file or a folder that could not be written or removed, or for data that it cannot read: the library
  catches nothing, DTF writes the exception in the log of the installation, with its stack trace, and Windows
  Installer writes `returned actual error code 1603` after it. A package ignores the result: no action fails
  an installation.
- The message of .NET Framework can name a file without its folder, as in `'file-in-use.txt'`: the data of
  the action, which the log holds before it, gives the folder.

**Removal.** A removal takes away the files of the package, the shortcuts, the registry values, the entry
among the installed applications and, per machine, the registration as an external tool; the folder of the
external tools stays. A removal that is not part of an upgrade also removes the data folder of who removes,
`%LOCALAPPDATA%\Bravo`, with the settings, as the removal of 1.0.x does, per machine and per user. The data
folders of the other users of the machine stay. A removal that a deployment tool runs in the system context
is the removal of the system, which has no such folder: it leaves the data folder of every user.

**A running application.** A silent installation closes, through Restart Manager, the applications that
hold the files it replaces, and the application ends when asked to
([a request to end](startup.md)): an upgrade over a running application needs no
restart of Windows. The application is not started again.

**How the packages are built.** One WiX project makes the four, from one source for the two contexts. It
first lays the application out in a folder, as a package installs it: the application published for
`win-x64` and the files of the page. The library is built apart, and DTF packs it with what it needs into one
file. The build validates each package against the rules of Windows Installer, and a warning fails it.

- The version is the one of the build ([Release](release.md)): the semantic version names the files, the
  file version of `Bravo.exe` is the version of the product.
- The packages of the application and of the library are the ones of their lock files: the application is
  restored once, in locked mode on GitHub Actions, and published without another restore.
- A release signs `Bravo.exe`, the assemblies of the host and the library before a package holds them,
  and each package after it is built and validated. Any other build signs nothing.
- The same project makes the two archives of a release: each is the folder of a runtime, as it is.

**Tests.** Continuous integration builds the packages and then installs them for real, each time in
silence, on a machine of its own that is thrown away: a first installation per machine and per user, the
installed application, the same with policies of the computer that it cannot read
([policies](policies.md)), another build of the same version installed while the application runs, the
public properties given to 1.0.14 and to this version, the upgrade from 1.0.14 with the data of a user and
the version hidden in the title of the window ([startup](startup.md)), a package of the other context, the
packages that carry the runtime, and every removal. Three removals more: one that fails after its files and
the registration are removed, which leaves the installation, the data of the user and the registration as
they were; one with rollback disabled, which removes them; and one while a file of the data folder is in
use, which removes the application, leaves that file, and names it in its log. The removal fails by an action
that the test adds to a copy of a package: no package has anything that exists for a test. The dialogs are
checked by hand.

- Two builds of one commit are, to Windows Installer, two products with the same version and the same
  files: they differ by the product code and the package code that each build gives a package. The test
  makes the other build from a copy of a package, with two new codes, and installs it over the first:
  what the release of a version does to a preview of it.
- The workflow of a release runs the same tests on its signed packages, and checks that the files of the
  host that a package installed carry the signature of the build.

## In the code

Windows Installer packages install the application
([ADR 0020](../decisions/0020-windows-installer-packages-built-with-wix-which-run-a-program-of-the-host.md));
this document describes them above. What a package cannot do with its tables it asks of
`Bravo.Setup.CA.dll`, the custom action library of `src/Bravo.Setup`
([ADR 0029](../decisions/0029-the-packages-run-a-custom-action-library-on-net-framework-which-writes-its-errors-in-the-log.md)):

| Part | Path |
| --- | --- |
| The entry points of the actions: each reads its data and calls what carries the action out | `CustomActions.cs` |
| The runtime that the library asks of Windows Installer, and the proxy and the requests of a send | `CustomAction.config` |
| The file that registers the application as an external tool of Power BI Desktop, and its icon | `ExternalTools/` |
| The events: what one carries, and its send with the SDK | `Telemetry/` |
| The removal of the data folder of a user | `UserData/` |

- The library finds no folder by itself: every path comes with the data of an action. A test gives it a
  folder of its own, under the temporary folder of the user, and nothing else to write in. The one name
  that the library holds is the one of the data folder (`UserDataFolder.Name`): `RemoveUserData` is given
  the folder of local application data, and removes that subfolder alone.
- The registration, the data folder and the events are static classes, with no layer between an entry point
  and them. A test calls them with folders of its own and with the connection string of an endpoint on the
  loopback address. No test calls an entry point, which needs an installation: the packages that continuous
  integration installs run them.
- An action of an event reads its data and makes the event whatever who installs chose, and sends it only
  for a yes. The packages that continuous integration installs, all with the events off, so prove at every
  installation that the package and the library name the keys of the data alike, and that the SDK loads in
  the process of an action.
- The registration is written with `DataContractJsonSerializer`, on the JSON writer of .NET Framework:
  indented, in UTF-8 with no byte order mark, a letter of any alphabet as it is.
- What the application and the installer must have alike is written once, in two files of
  `src/Bravo.Desktop/Telemetry/` that the library compiles too, and that are therefore in C# 7.3:
  `ReleaseTelemetry.cs`, the connection string of the releases, and `TelemetryIdentity.cs`, the identifiers
  that stand for the names of the computer and of the user. The library still references no project. Only
  the line that computes the SHA-256 differs between the two frameworks, under `#if NETFRAMEWORK`: the tests
  of the identifiers are one file as well, which both test projects compile, so that each framework runs the
  vectors of 1.0.x.
- The entry points of the events pass the connection string to the send. Every build of the library is the
  same: only a package runs it.
- The library is on .NET Framework 4.6.2, which Windows 10 version 1607 and Windows Server 2016
  [have](https://learn.microsoft.com/dotnet/framework/install/on-windows-and-server), the oldest that a
  package installs on: the compiler refuses an API that came later. Its language is C# 7.3, the version of
  that framework, with no nullable reference types. It references two packages, DTF and the SDK of
  Application Insights in the version of the application. An assembly of a package could need a binding
  redirect, which only `CustomAction.config` could hold: a send loads the SDK and
  `System.Diagnostics.DiagnosticSource` alone, which need none, and a change of the SDK or of what the
  library calls of it is checked again for one. That file asks for version 4 with the
  [policy of version 2.0](https://learn.microsoft.com/dotnet/framework/configure-apps/file-schema/startup/startup-element),
  `useLegacyV2RuntimeActivationPolicy`: DTF asks for the runtime through the legacy activation, which .NET
  Framework 4 otherwise limits to version 2.0, and no action would run. The same file gives the default
  proxy, the one of the system, the Windows credentials
  ([`defaultProxy`](https://learn.microsoft.com/dotnet/framework/configure-apps/file-schema/network/defaultproxy-element-network-settings)),
  and sends the body of a request with its headers
  ([`expect100Continue`](https://learn.microsoft.com/dotnet/framework/configure-apps/file-schema/network/servicepointmanager-element-network-settings)):
  without it, the SDK waits for `100 Continue` before it. The library reads no clock: the SDK gives an event
  its time.
- A new action is a method with `[CustomAction]` in `CustomActions`, and a `SetProperty` and a `CustomAction`
  of the same name in `Package.wxs`.
- The library writes nothing in the log: DTF writes the exception of an action with `Session.Log`, as 1.0.x
  wrote its own. Windows Installer reads a name in brackets in such a line as a property, so a path that holds
  one, such as a folder of the installation chosen with one, is in the log without it.
- The tests are built for .NET Framework 4.7.2, the oldest that xUnit v3 runs on, and run on the one of the
  machine, which a runner has in version 4.8.x: nothing runs the library on 4.6.2. The tests of the
  events post to `TestIngestion`, on the loopback address ([telemetry](telemetry.md)).

The packages are one WiX project, `installer/Bravo.Installer.wixproj`, on the WiX SDK 5.0.2 that its first
line names. It is not a project of the solution: a build of the solution makes no package.

| Part | File of `installer/` |
| --- | --- |
| Which package a build makes, its file name, the validation rules that are turned off and why, and the targets that a build is asked for | `Bravo.Installer.wixproj` |
| The folder of the application as a package installs it, which is its publish and the files of the page, the build of the library, and the archive of a folder | `Stage.targets` |
| What signs a file, and with which certificate | `Sign-Files.ps1` |
| What checks the signature of a file: after it is signed, and on the files that a package installed | `Confirm-Signature.ps1` |
| The version that the packages of a commit get, read without building them | `Get-BuildVersion.ps1` |
| The package: identity, upgrade, choices, folders, files, registry values, shortcuts, what it runs and when | `Package.wxs` |
| The dialog set, which is the one of WiX with two dialogs replaced | `Dialogs.wxs` |
| The texts | `Package.en-us.wxl` |
| The licence and the two images of the dialogs | `assets/` |
| The real installations that continuous integration runs | `tests/Test-Packages.ps1` |

- A build is asked for a target, which reads the version of the build and builds the project again with
  it: `BuildPackage` for the one package that `BravoScope` and `BravoSelfContained` name, `BuildPackages`
  for the four, `BuildRelease` for the six files, which are the four packages and the two archives. The
  version is computed in a target, after the names of the files are fixed: a build that is not given it
  stops and says so. `ReadBuildVersion` is the one place that says which of the versions that the package
  computes names the files, and which is the version of the product.
- Before a package is built, `web/` has made the release bundle: `npm ci`, then `npm run build:Release`. The
  build of the installer never runs npm, and stops with these two commands when the bundle is missing.
- Every action of `Package.wxs` loads the library from the `Binary` table of the package: the library is not
  installed. Each action has its data written by a `SetProperty` of its own name just before it. The actions
  that cannot be taken back are scheduled one before the other up to `InstallFinalize`: `ReportInstall`,
  `ReportUninstall`, then `RemoveUserData`. An action added after `RemoveUserData` could fail a removal that
  has already removed the data: `tests/Test-Packages.ps1` reads in the tables of each package that none is
  there.
- `Package.wxs` is one source for the two contexts: the build defines `Scope`, and what differs is inside
  `<?if?>`. Its public properties, registry values, folders and product names are the ones of 1.0.x, which
  this document lists above.
- `Stage.targets` publishes `Bravo.Desktop` with `dotnet publish` for `win-x64` into the layout of its
  runtime, and builds `Bravo.Setup` with `dotnet build` into `artifacts/installer-stage/setup/`, where DTF
  writes `Bravo.Setup.CA.dll`. The library is built for any processor: the stub of DTF is a 32-bit one, and
  a runtime identifier would put a 64-bit assembly in it.
- `Bravo.Desktop.csproj` declares `win-x64`, so its lock file holds the packages of that publish: the
  application is restored once, in locked mode on GitHub Actions as every restore, and published with
  `--no-restore`. A restore of the application downloads the three runtime packs of `win-x64`. The library
  is restored by its build, from its lock file.
- A layout is made again when a file of `src/`, of the page, of `policies/` or of the build rules is newer
  than it, when one was added or deleted, and when the build is of another commit, or asks for another
  version or another signature: the names of those files and what was asked are kept beside the layout. The
  application has the version and the commit of its build in itself; the library is built again for its
  files and its signature alone. The two packages of one runtime hold the same files: the second one
  takes the cabinet that the first one compressed, kept beside the layout and removed with it.
- `BravoSigning` says what a build signs with, and `Sign-Files.ps1` what each value needs: `KeyVault`, the
  certificate of the publisher, for a release; `TestCertificate`, a certificate of the current user, for a
  run that publishes nothing. `Stage.targets` signs `Bravo.Setup.CA.dll`, and in a layout `Bravo.exe` and
  every `Bravo*.dll`, as part of making them: a new assembly of the host is signed by its name. The library
  is signed after DTF has packed it, and the signature covers the assemblies packed in it: the stub of DTF
  finds them by reading its own file, which the signature does not change but at its end. The package is
  signed by the target `SignMsi` of the WiX SDK, after the validation and before the copy to
  `artifacts/installer`. Without `BravoSigning` nothing is signed.
- The archive of a layout is written beside the packages, outside the layout: everything in a layout is
  installed.
- A package is the release build of the application: `Stage.targets` passes `-p:BravoReleaseBuild=true` to
  its publish.
  The `Bravo.exe` of a layout is therefore the same instance as an installed Bravo, with the same data
  folder.
- The build validates a package against the rules of Windows Installer (ICE), also on a developer's
  machine, and a warning fails it. `Bravo.Installer.wixproj` says why each rule that is turned off is.
- A package is validated where the build writes it, under `artifacts/obj`, at a path that is the root of the
  repository and up to 143 characters more: the longest is the one of the package per user that uses the
  installed runtime, in a build that is not a public release. When that path is too long the build stops
  with `WIX0301`, "Failed to open the database", which does not name the cause. Measured with a root of 110
  characters: a path of 253 characters fails, and the one of a public release, 241, does not. A clone in a
  deep folder, such as a temporary one, needs a shorter root.
- `Dialogs.wxs` is derived from three files of WiX, under their licence: what differs from them is marked.
- `tests/Test-Packages.ps1` installs and removes Bravo on the machine that runs it, so it refuses to run
  outside GitHub Actions: a package is installed on a runner, or on a machine that can be thrown away. What
  a test needs of a package that the package does not have, such as a removal that fails, it adds to a copy
  of the package (`New-PackageWithFailingRemoval`): nothing in `Package.wxs` exists for a test.
- A package is a release build, whose library and application send to the telemetry of the product.
  `tests/Test-Packages.ps1` gives every installation `INSTALLERTELEMETRYENABLED=0`, and reads in the tables
  of each package that a first installation without it checks the box all the same, as in 1.0.x. For the
  application it writes the policy of the computer `TelemetryEnabled` = 0 before its first installation,
  keeps it through the test of the policies that cannot be read, and removes it at its end. After each run
  of the application it checks that the data folder holds no telemetry waiting to be sent, and after each
  run that opens the window that its log says that the policy turned telemetry off
  ([telemetry](telemetry.md)).
- The tests take the semantic version and the file version of the build, and no version of their own.
  `New-OtherBuild` gives a copy of a package another product code and another package code, as
  `New-PackageWithFailingRemoval` adds its action to a copy: both go through `New-ChangedPackage`.
