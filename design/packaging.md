# Packaging

On Windows the app ships as a per-machine MSI. It installs the packaged shell, with the host inside, and
replaces any installed copy of Bravo 1.x.

## Layout

- `Bravo.exe`, the shell's executable, sits in the root of the install folder, where 1.x put its own
  executable. Shortcuts and the Power BI Desktop external tool file point to that path.
- The shell's files are in `resources\app.asar`, which contains only the compiled JavaScript and
  `package.json`.
- The host is published self-contained to `resources\host`, outside the archive, because an executable
  can't run from inside an asar archive.

## Fuses

- Fuses are flipped on the packaged executable, after packaging and before signing.
- The fuses that would let the command line or the environment run the executable as Node.js or attach a
  debugger are off, and so is the extra privilege of `file:` URLs.
- The executable loads only `app.asar`, and only if its hash matches the one the packager embedded.
- All other fuses keep Electron's defaults.

## Version

- The product has a single numeric version: the `AssemblyFileVersion` from Nerdbank.GitVersioning
  (`major.minor.patch.height`). It is both the file and product version of `Bravo.exe` and the MSI's
  `ProductVersion`, because the packager and Windows Installer accept only numbers. The host shows the SemVer
  version in the web UI.
- Windows Installer ignores the fourth field, so a build replaces any other build of the same release.

## MSI

- The UpgradeCode, product name, manufacturer and install folder (`ProgramFiles64Folder\SQLBI\Bravo`, ID
  `INSTALLFOLDER`) are the ones Bravo 1.x used, and they never change. Windows Installer finds installed
  copies of 1.x through them, and administrators may set `INSTALLFOLDER`.
- The major upgrade runs after `InstallValidate`, so the old product is fully removed before the new files are
  installed. An older version can't be installed over a newer one.
- The MSI requires build 14393 or later: Electron requires Windows 10, and .NET 10 requires Windows 10
  version 1607 or Windows Server 2016. The build number is read from the registry, because Windows Installer
  documents no `VersionNT` or `WindowsBuild` values after Windows 8.1.
- Upgrading from 1.x keeps `%LOCALAPPDATA%\Bravo`, because 1.x deletes that folder only when it's uninstalled
  on its own.

## Build

- A single MSBuild project builds the web UI, publishes the host, packages the shell and builds the MSI,
  because Nerdbank.GitVersioning provides the version to MSBuild and WiX is built with MSBuild.
- The project isn't part of the solution. WiX builds only on Windows, CI also builds the solution on Linux and
  macOS, and every build of the solution would otherwise package the whole app.

## Tests

- The installation test really installs and uninstalls the app, so it only runs on GitHub Actions, on a fresh
  runner for each scenario: a clean machine, and an upgrade from each per-machine package of 1.0.14.
- After installing, the install folder must contain exactly the files in the MSI: no file left over from 1.x
  and none of ours missing. After uninstalling, nothing of the product may remain except user data.
- 1.0.14 sends installer telemetry to the production resource. The test installs it with
  `INSTALLERTELEMETRYENABLED=0`, never uninstalls it on its own (the uninstall during an upgrade sends
  nothing), and blocks the Application Insights endpoint in the hosts file.
