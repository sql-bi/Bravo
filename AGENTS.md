# AGENTS.md

Bravo for Power BI is a Windows desktop tool. This repository holds its web UI, in `web/`, its .NET projects, in
`src/` with their tests in `tests/`, development scripts, in `scripts/`, and the assets of the application and of
its installer.
[docs/design/projects.md](docs/design/projects.md) describes the .NET projects, including those not created yet.

## Build

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |
| Build the .NET projects | `dotnet build Bravo.slnx` | repository root |
| Run the tests | `dotnet test --solution Bravo.slnx` | repository root |

The .NET build copies the web UI that `npm run build` produced, so build the web UI first when the page matters.

## The web UI in a browser

Test every change to the web UI in a browser this way.

- `dotnet run scripts/serve-web.cs`, from the repository root, starts Bravo without a window on port 5180 and
  prints the address of the web UI with the API token, such as `http://127.0.0.1:5180/#token=<token>`. Open that
  address: without the fragment, the page can't call the API.
- In the Claude desktop app, the `bravo` entry of `.claude/launch.json` runs the same command. Its preview opens
  the address without the token, so navigate to the address that the command printed.
- The script serves the web UI from `web/wwwroot` and `web/dist`, so after `npm run build` a reload shows the
  change. After a change to the .NET code, restart the script, which gives a new token.
- The page's calls to routes of Bravo 1.x, such as `api/GetOptions`, fail with 404 until they move to the new
  API, as [docs/design/web-ui.md](docs/design/web-ui.md) explains. Those failures, and the errors that the page
  logs for them, are expected; any other error in the console is a bug.

## C# files

- Save every `.cs` file as UTF-8 with a byte order mark and with CRLF line endings, as `.editorconfig` says.
  Tools that write files directly don't apply `.editorconfig`, so check the result.
- The projects don't use implicit usings: each file has the `using` directives it needs.

## Design

`docs/design/` holds what the code can't show: rules, constraints and the reasons for them. Read the file for
the area you change before you change it.
