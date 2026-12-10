# AGENTS.md

## The application

Bravo for Power BI is a desktop tool. Version 3 is a rewrite in progress: for now the repository holds the
web UI and the assets that the rewrite reuses.

## Layout

| Folder | Content |
| --- | --- |
| `web/` | The web UI, written in TypeScript and bundled with webpack. Its static files are in `web/wwwroot`. |
| `src/Bravo.Host/Assets/` | The date templates and their JSON schemas. |
| `shell/assets/` | The application icon and the startup image. |
| `installer/wix/assets/` | The images, the license text and the external tool file of the installer. |
| `policies/` | The Group Policy templates. |

## Build

| Task | Command | Run from |
| --- | --- | --- |
| Install the packages of the web UI | `npm ci` | `web/` |
| Build the web UI | `npm run build` | `web/` |

`npm run build` writes the bundle to `web/dist`.

## Source files

`.cs` files are UTF-8 with a byte order mark and have CRLF line endings.
