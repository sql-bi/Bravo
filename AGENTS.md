# AGENTS.md

Bravo for Power BI is a Windows desktop tool. So far this repository holds its web UI, in `web/`, and the
assets of the application and of its installer. The .NET projects aren't created yet;
[docs/design/projects.md](docs/design/projects.md) describes them.

## Build

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |

## Design

`docs/design/` holds what the code can't show: rules, constraints and the reasons for them. Read the file for
the area you change before you change it.
