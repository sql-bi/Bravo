# AGENTS.md

## The application

Bravo for Power BI is a desktop tool. It is being rewritten, and so far it has two parts:

- The host, a .NET process that serves the web UI and an HTTP API on a loopback port.
- The web UI, a single page in TypeScript that calls the API.

## Layout

| Folder | Content |
| --- | --- |
| `src/Bravo.Host/` | The host. `Assets/` holds the date templates and their JSON schemas, which nothing uses yet. |
| `tests/Bravo.Host.Tests/` | The host's tests. They start the host in the test process and call the API over HTTP, and their folders mirror the host's. |
| `web/` | The web UI, bundled with webpack. Its static files are in `web/wwwroot`. |
| `design/` | The design decisions that the code can't show. Read the file for the area you change. |
| `shell/assets/` | The application icon and the startup image. |
| `installer/wix/assets/` | The images, the license text and the external tool file of the installer. |
| `policies/` | The Group Policy templates. |

## Build, test and run

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |
| Build the host and its tests | `dotnet build Bravo.slnx` | the repository root |
| Run the tests | `dotnet test --solution Bravo.slnx` | the repository root |
| Run the host | `dotnet run --project src/Bravo.Host` | the repository root |

- `npm run build` writes the bundle to `web/dist`. The host's build copies `web/wwwroot` and `web/dist`
  to the `wwwroot` folder next to the executable. It doesn't run npm, so build the web UI first, and
  after a change to the web UI build it again and restart the host.
- Build output goes to `artifacts/`.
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
