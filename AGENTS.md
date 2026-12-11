# AGENTS.md

## The application

Bravo for Power BI is a desktop tool. It is being rewritten, and so far it has three parts:

- The host, a .NET process that serves the web UI and an HTTP API on a loopback port.
- The web UI, a single page in TypeScript that calls the API.
- The shell, an Electron application in TypeScript that starts the host and shows the web UI in its
  window.

## Layout

| Folder | Content |
| --- | --- |
| `src/Bravo.Host/` | The host. `Assets/` holds the date templates and their JSON schemas, which nothing uses yet. |
| `tests/Bravo.Host.Tests/` | The host's tests. They start the host in the test process and call the API over HTTP, and their folders mirror the host's. |
| `web/` | The web UI, bundled with webpack. Its static files are in `web/wwwroot`. |
| `shell/` | The shell. Its tests, in `shell/tests`, drive the real shell with Playwright. `shell/assets` holds the application icon and the startup image. |
| `design/` | The design decisions that the code can't show. Read the file for the area you change. |
| `installer/wix/` | The WiX project that builds the MSI. `tests/` contains the installation test, which only runs in CI, and `assets/` contains the installer's images, license text and external tool file. |
| `policies/` | The Group Policy templates. |

## Build, test and run

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |
| Build the host and its tests | `dotnet build Bravo.slnx` | the repository root |
| Run the host's tests | `dotnet test --solution Bravo.slnx` | the repository root |
| Run the host | `dotnet run --project src/Bravo.Host` | the repository root |
| Install the packages of the shell | `npm ci` | `shell/` |
| Run the shell | `npm start` | `shell/` |
| Run the shell's tests | `npm test` | `shell/` |

- `npm run build` writes the bundle to `web/dist`. The host's build copies `web/wwwroot` and `web/dist`
  to the `wwwroot` folder next to the executable. It doesn't run npm, so build the web UI first, and
  after a change to the web UI build it again and restart the host.
- In `shell/`, `npm start` and `npm test` build the shell and the host before they run, but not the
  web UI. The shell starts the host from the build output.
- The host's build fails while a host from the build output is running. Stop it first: the shell, or
  the `host` server of Claude Code.
- The shell's tests open the application's window, so they need a desktop session.
- Building the MSI also builds the web UI, publishes the host as a self-contained app and packages the shell,
  so run `npm ci` in `web/` and `shell/` first. It only works on Windows and needs the full git history to
  compute the version. The packaged app ends up in `artifacts/package/Bravo-win32-x64` (start it with
  `Bravo.exe`), and the MSI in `artifacts/bin/Bravo.Installer/Release/Bravo.msi`.
- The installation test, `installer/wix/tests/Test-Installation.ps1`, installs the MSI on the machine it runs
  on, so it only runs on GitHub Actions. To inspect the MSI without installing it, extract it with
  `msiexec /a <msi> /qn TARGETDIR=<folder>`.
- Build output goes to `artifacts/`, and the shell's to `shell/dist`.
- `global.json` pins the .NET SDK and selects Microsoft Testing Platform as the test runner.

## Open the web UI in a browser

1. Run the host on a fixed port in the Development environment:
   `dotnet run --project src/Bravo.Host -- --port=5180 --environment=Development`
   In Claude Code, the `host` server in `.claude/launch.json` runs this command.
2. The host logs a line such as `Open the web UI at http://127.0.0.1:5180/#token=...`. Open that
   address. The token changes at every start.

The address without the token shows only a message. In the Development environment the page writes to
the browser console; otherwise it silences it.

## Source files

`.cs` files are UTF-8 with a byte order mark and have CRLF line endings.
