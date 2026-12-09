# Installer

The application is installed with four MSI packages, built from `installer/Bravo.Installer.wixproj` with the WiX
Toolset 5 SDK. The packages install the application per machine or per user, with or without the .NET runtime, and
run the custom actions of `Bravo.Setup` ([installer custom actions](installer-custom-actions.md)). The installer
project isn't in `Bravo.slnx`, so a restore or a build of the solution skips it.

## How it works

### Packages

| Package file | Installation context | .NET runtime | Product name | Installation folder |
| --- | --- | --- | --- | --- |
| `Bravo.<version>.x64.msi` | Per machine | Included | Bravo for Power BI | `%ProgramFiles%\SQLBI\Bravo` |
| `Bravo.<version>.x64-userinstaller.msi` | Per user | Included | Bravo for Power BI (User) | `%LOCALAPPDATA%\Programs\SQLBI\Bravo` |
| `Bravo.<version>.x64-frameworkdependent.msi` | Per machine | Required | Bravo for Power BI | `%ProgramFiles%\SQLBI\Bravo` |
| `Bravo.<version>.x64-frameworkdependent-userinstaller.msi` | Per user | Required | Bravo for Power BI (User) | `%LOCALAPPDATA%\Programs\SQLBI\Bravo` |

`<version>` is the semantic version of the build, such as `1.1.0-beta.1`. A release also has two portable archives,
`Bravo.<version>.x64-portable.zip` and `Bravo.<version>.x64-frameworkdependent-portable.zip`, which contain the
same files as the packages. An installed copy derives the name of its release file from these names
([updates](updates.md#release-files)).

- A framework-dependent installation needs the .NET Desktop Runtime 10 and the ASP.NET Core Runtime 10. No package
  installs or checks for the .NET runtime or the WebView2 Runtime. The application reports a missing WebView2
  Runtime when it starts ([main window](main-window.md#failures)).
- A per-user package sets `ALLUSERS=2` and `MSIINSTALLPERUSER=1`, so a standard user installs it without elevation
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/allusers)).
- The only launch condition is Windows build 14393 or later, which is Windows 10 version 1607 and Windows Server
  2016, the oldest Windows versions that both .NET 10 and the WebView2 Runtime support.
- A package installs every file in the application folder that the build stages, the registry values, and the
  shortcuts that the user chose. The per-machine packages also register the application as a Power BI Desktop
  external tool, because only an administrator can write to the folder where Power BI Desktop looks for external
  tools.

### Values that installed versions and deployments depend on

Installed versions depend on these values when a package upgrades them, and so do the command lines and scripts
that administrators use to deploy the packages. Never change them:

| Value | Per machine | Per user |
| --- | --- | --- |
| UpgradeCode | `{888BDB48-B16A-4D9A-8FE6-0206897B1162}` | The same |
| Product name and Manufacturer | Bravo for Power BI, SQLBI | Bravo for Power BI (User), SQLBI |
| Default installation folder | `ProgramFiles64Folder\SQLBI\Bravo` | `ProgramFilesFolder\SQLBI\Bravo`, which is `%LOCALAPPDATA%\Programs\SQLBI\Bravo` in a per-user installation ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/installation-context)) |
| Registry key | `HKLM\Software\SQLBI\Bravo` | `HKCU\Software\SQLBI\Bravo` |
| Registry values | `installFolder`, `desktopShortcutEnabled`, `programMenuShortcutEnabled`, `installerTelemetryEnabled`, `applicationTelemetryEnabled`, all REG_SZ | The same |
| Shortcut components | `DesktopShortcut` `{8C035041-08C9-44CB-B254-D66DA096C53D}`, `ProgramMenuShortcut` `{B6EB02B3-E16E-4661-89E4-A46C50815577}`, with the REG_DWORD key paths `desktopShortcutInstalled` and `programMenuShortcutInstalled` in `HKCU\Software\SQLBI\Bravo` | The same |

The package file names never change either, and neither do the file name, `name`, and `arguments` of the external
tool registration ([installer custom actions](installer-custom-actions.md#external-tool-registration)).

The public properties are `INSTALLFOLDER` and four choices: `DESKTOPSHORTCUTENABLED`, `PROGRAMMENUSHORTCUTENABLED`,
`INSTALLERTELEMETRYENABLED`, and `APPLICATIONTELEMETRYENABLED`.

- On the command line, `1` turns a choice on, and any other value turns it off. Without a value, a first
  installation turns it on, and an upgrade or an uninstall uses the value that the installed package wrote to the
  registry.
- The package writes `1` to the registry for a choice that is on. A choice that is off is a property without a
  value, which is how Windows Installer represents a cleared check box
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/checkbox-control)), so its registry value is
  empty.
- The package writes `INSTALLFOLDER` to `installFolder` but never reads it back, so an upgrade installs to the
  default folder unless the command line sets it again.
- `TELEMETRYUSERID` is accepted and ignored. The custom actions compute the telemetry user ID.

The application reads two of the registry values, only as REG_SZ: `installFolder` to find its installation context,
and `applicationTelemetryEnabled` as the initial telemetry setting when it has no settings file
([settings and policies](settings-and-policies.md#settings-file)). `RegistryInstallationReader` reads them.

### Upgrades

- A package upgrades an installed version with the same UpgradeCode in the same installation context, which is a
  major upgrade. Windows Installer doesn't upgrade across installation contexts, so a per-user package installs next
  to a per-machine installation, and the reverse
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/major-upgrades)).
- A package's ProductVersion is the file version of `Bravo.exe`. Windows Installer compares only its first
  three fields ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/productversion)), and every build of a
  version has the same three fields, so the packages allow upgrades between builds of the same version. A release
  then replaces a preview of the same version, and an earlier build of a version also replaces a later one.
- A package doesn't install over a later version. The installation shows a message and stops.
- The installed version is uninstalled completely before the new files are copied (`afterInstallValidate`). If the
  new installation then fails, neither version is installed
  ([WiX documentation](https://docs.firegiant.com/wix/schema/wxs/majorupgrade/)).
- Windows Installer decides whether to install a component before it uninstalls the installed version. It doesn't
  install a component whose key file is already on disk with a higher version
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/replacing-existing-files)), and the uninstall
  then deletes that file. Installed versions can have `System.IO.Compression.Native.dll` with the version
  42.42.42.42424, higher than the version in the .NET runtime of the self-contained packages. So in those packages
  the file is a companion file of `Bravo.exe` in its component, and Windows Installer installs it whenever it
  installs `Bravo.exe` ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/companion-files)).
- If the application is running, Restart Manager closes it so that the files can be replaced, and the installation
  doesn't require a restart ([application host](application-host.md#rules)). The application doesn't start again.
- A major upgrade keeps the user's data directory, and runs `ReportInstall` but not `ReportUninstall`.

### Custom actions

| Custom action | Entry point | Packages | When it runs | Account |
| --- | --- | --- | --- | --- |
| `RegisterExternalTool` | `RegisterExternalTool` | Per machine | An installation, after `InstallFiles` | Local System |
| `RollbackExternalTool` | `UnregisterExternalTool` | Per machine | The rollback of `RegisterExternalTool` | Local System |
| `ReportInstall` | `ReportInstall` | All | An installation | The user who runs it |
| `ReportUninstall` | `ReportUninstall` | All | An uninstall that isn't part of a major upgrade | The user who runs it |
| `RemoveUserData` | `RemoveUserData` | All | An uninstall that isn't part of a major upgrade, as the last action before `InstallFinalize` | The user who runs it |

- These custom actions are deferred or rollback custom actions, so they run from the installation script, and their
  input is `CustomActionData`, which is set by a `SetProperty` element scheduled before each one
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/obtaining-context-information-for-deferred-execution-custom-actions)).
- `Bravo.Setup.CA.dll` is stored in the Binary table and isn't installed. Windows Installer extracts it for each
  of these custom actions, so none of them, elevated or not, runs a file from the installation folder, which a user
  might be able to change when the installation folder isn't the default one.
- They have `Return="ignore"`, so a failed custom action never fails an installation or an uninstall. Only the
  Windows Installer log shows the failure, where DTF writes the exception followed by a line that contains
  `returned actual error code 1603`.
- The only other custom action that starts a program, `LaunchApplication`, starts the installed `Bravo.exe` from
  the exit dialog if the user selects its check box. It runs in the installer's user interface, as the installing
  user.
- A sent telemetry event can't be recalled, and a deleted data directory can't be restored. So `ReportInstall`,
  `ReportUninstall`, and `RemoveUserData` are the last actions before `InstallFinalize`, where no later action can
  fail and start a rollback, and `RemoveUserData` is the last of them. An uninstall that fails earlier keeps the
  data directory. They aren't commit custom actions, because Windows Installer doesn't run those when rollback is
  disabled with the `DISABLEROLLBACK` property or the DisableRollback policy
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/commit-custom-actions)).
- The three actions run as the installing user, in the per-machine packages too, because the telemetry user ID and
  the data directory belong to that user. `TerminalServerAware="yes"` keeps the impersonation on a Remote Desktop
  Session Host
  ([Microsoft Learn](https://learn.microsoft.com/windows/win32/msi/using-windows-installer-with-a-terminal-server)).
  When a deployment tool installs in the system context, the installing user is the system account. The telemetry
  user ID is then the same for every user on the computer, and an uninstall deletes no user's data directory.
- An uninstall deletes the data directory of the user who uninstalls, in both installation contexts
  ([installer custom actions](installer-custom-actions.md#data-directory)). `RemoveUserData` gets only
  `[LocalAppDataFolder]`.
- Every uninstall of a per-machine package deletes `bravo.pbitool.json` with a `RemoveFile` element, and keeps the
  folder, because other tools register there. The uninstall that a major upgrade runs deletes it too, and the new
  installation writes it again.

### Build

Building the packages requires the .NET SDK that `global.json` specifies, the .NET Framework 4.6.2 developer pack,
PowerShell 7, and the web UI release bundle ([web UI](web-ui.md#build)). Run these commands from the
repository root:

```powershell
cd web; npm ci; npm run build:Release; cd ..
dotnet restore installer/Bravo.Installer.wixproj --locked-mode
dotnet build installer/Bravo.Installer.wixproj -c Release --no-restore -t:BuildPackages
```

| Target | Output in `artifacts/installer/en-US` |
| --- | --- |
| `BuildPackage` | The package that `BravoScope` (`perMachine` or `perUser`) and `BravoSelfContained` (`true` or `false`) select |
| `BuildPackages` | The four packages |
| `BuildRelease` | The four packages and the two portable archives |

- Nerdbank.GitVersioning computes the version in a target, after MSBuild evaluates the project, so each entry point
  runs `ReadBuildVersion` and then builds the project again with the version as a global property.
  `installer/Get-BuildVersion.ps1` returns the semantic version and the file version without building anything.
- `installer/Stage.targets` stages what the packages contain in `artifacts/installer-stage`. `BuildSetupLibrary`
  builds `Bravo.Setup` as a release build. `StageApplication` publishes `Bravo.Desktop` as a release build for
  `win-x64`, once for each deployment, and adds `wwwroot` (the static files of `web/wwwroot` and the release bundle
  from `artifacts/web`) and `policies` (the policy templates). Both targets are incremental.
- `Package.wxs` installs every file in the staged folder. To add a file to the packages, stage it in
  `Stage.targets`.
- A release build of `Bravo.dll` and `Bravo.Setup.dll` has the telemetry connection string in the
  `BravoTelemetryConnectionString` assembly metadata ([telemetry](telemetry.md#connection-string)). The build
  checks both assemblies with `installer/Confirm-AssemblyMetadata.ps1` and fails if the metadata is missing.
- WiX runs the Windows Installer ICE validation on every package, and a warning fails the build. The project file
  says why it suppresses ICE60, ICE61, and ICE80.
- WiX builds each package in a folder whose path is about 140 characters longer than the repository path. If that
  path exceeds about 250 characters, the build fails with WIX0301. Clone the repository into a shorter path.
- Nothing is signed unless `BravoSigning` is set to `KeyVault` or `TestCertificate`. `installer/Sign-Files.ps1`
  describes both, and signs `Bravo.exe`, the `Bravo*.dll` assemblies, `Bravo.Setup.CA.dll`, and the packages. The
  release workflow (`.github/workflows/release.yml`) runs `BuildRelease` with `KeyVault` for a release and with
  `TestCertificate` for a dry run.
- A staged `Bravo.exe` is a release build. It uses `%LOCALAPPDATA%\Bravo` and the installed application's single
  instance, and it sends telemetry to the Application Insights resource of the releases. Don't start it on a
  development machine.

### Dialogs

`installer/Dialogs.wxs` is a copy of the WiX 5.0.2 `WixUI_InstallDir` dialog set, which is how WiX documents
customizing a dialog set ([WiX documentation](https://docs.firegiant.com/wix/tools/wixext/wixui/)). The folder
dialog has the two shortcut check boxes, and in a first installation the ready dialog has the two telemetry check
boxes. The exit dialog has a check box that starts `Bravo.exe` as the installing user. The texts are in
`installer/Package.en-us.wxl`.

## Rules

- Never change the values that installed versions and deployments depend on.
- Add a file to the packages by staging it in `Stage.targets`, not with a `File` element. A file that installed
  versions have with a higher version needs a `File` element as a companion of `Bravo.exe`, as
  `System.IO.Compression.Native.dll` has. The package tests find such a file after an upgrade from 1.0.14.
- Run the custom actions of the installation script only from the library in the Binary table. Never run a file
  from the installation folder in them.
- Set `Return="ignore"` on every custom action that calls the library.
- Keep `ReportInstall`, `ReportUninstall`, and `RemoveUserData` as the last actions before `InstallFinalize`, with
  `RemoveUserData` last, and don't make them commit custom actions.
- Pass only `[LocalAppDataFolder]` to `RemoveUserData`.
- Build `Bravo.Setup` and `Bravo.Desktop` as release builds, and keep the metadata check.
- Change the WiX SDK in the project's `Sdk` attribute and the WiX packages in `Directory.Packages.props`
  together. They stay at 5.0.2, because from WiX 6, organizations that use WiX to generate revenue must
  pay the Open Source Maintenance Fee ([WiX documentation](https://docs.firegiant.com/wix/osmf/)).
- Mark every change in `Dialogs.wxs` with an ID or a comment that starts with "Bravo".
- Never install a package on a development machine. The package tests install the packages on a CI runner.

## Tests

The build fails if a package has an ICE warning, or if a release build lacks the connection string. On a CI runner,
where every restore is in locked mode, it also fails if a lock file doesn't match.

`installer/tests/Test-Packages.ps1` installs, upgrades, and uninstalls the packages silently, as a deployment tool
does. It runs only on a GitHub Actions runner. The `test-installer` job of the CI workflow runs it on unsigned
packages, and the `test` job of the release workflow runs it on the signed ones. The script turns telemetry off for
the whole run, with `INSTALLERTELEMETRYENABLED=0` on every installation and on every uninstall of an earlier
version, and with the `TelemetryEnabled` machine policy for the application.

- After every installation that leaves a single product installed, the installation folder has exactly the package
  files, with their sizes, and the registry values exist and are REG_SZ.
- A first installation per machine and per user, the installed application (its title, its .NET runtime, its log,
  and exit code 5 when it can't read the policies), an upgrade to another build while the application runs, and
  the uninstall.
- The same public properties give version 1.0.14 and the packages the same choices, folder, and shortcuts.
- Upgrades from 1.0.14 with the framework-dependent packages, per machine and per user, and with the self-contained
  per-machine package keep the choices and the user's data, and the application starts afterward.
- The uninstall of version 1.0.14 and the uninstall of the packages both delete the data directory of the user who
  uninstalls.
- An installation next to one in the other installation context, the self-contained per-user package, an uninstall
  that fails after the files are removed, an uninstall with rollback disabled, and an uninstall while a file in the data
  directory is in use.
- In the package tables, the installer telemetry choice is on by default, `RemoveUserData` is the last action
  before `InstallFinalize`, and every package contains the application files and none that only the build needs.

The release workflow passes `-SignerThumbprint`, so the tests also check that the installed `Bravo.exe` and
`Bravo*.dll` files are signed with the same certificate as the packages. Both jobs upload the Windows Installer logs
when the tests fail.

No test covers the dialogs, a Remote Desktop Session Host, an installation in the system context, a per-machine
uninstall by a standard user, an uninstall while the application runs, an `Install` or `Uninstall` event that is
actually sent, or the rollback of `RegisterExternalTool`. To check the dialogs, download the `installer-packages`
artifact of a CI run and install a package on a disposable machine.
