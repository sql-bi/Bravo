# AGENTS.md

Bravo for Power BI is a Windows desktop tool. This repository holds its web UI, in `web/`, its .NET projects, in
`src/` with their tests in `tests/`, and the assets of the application and of its installer.
[docs/design/projects.md](docs/design/projects.md) describes the .NET projects, including those not created yet.

## Build

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |
| Build the .NET projects | `dotnet build Bravo.slnx` | repository root |
| Run the tests | `dotnet test --solution Bravo.slnx` | repository root |

The .NET build copies the web UI that `npm run build` produced, so build the web UI first when the page matters.

## C# files

- Save every `.cs` file as UTF-8 with a byte order mark and with CRLF line endings, as `.editorconfig` says.
  Tools that write files directly don't apply `.editorconfig`, so check the result.
- The projects don't use implicit usings: each file has the `using` directives it needs.

## Design

`docs/design/` holds what the code can't show: rules, constraints and the reasons for them. Read the file for
the area you change before you change it.
