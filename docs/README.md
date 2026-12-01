# Documentation

Each fact has one home; other documents link to it.

| Where | What lives there |
| --- | --- |
| [`spec.md`](spec.md) | What 1.1.0 must be: the product, the guarantees for users of 1.0.x, the rules for every component |
| [`architecture.md`](architecture.md) | What holds across the files of the system and no one file shows, today for the network, the user settings, the policies, the diagnostics, telemetry, the update check, the startup sequence, the single instance, the main window with WebView2, the HTTP API between the web UI and the host, the tests and the build of the web UI, the installer (the MSI packages and their custom action library), the projects and the repository layout, the build rules, CI and the release workflow: the components and their dependency rules, the invariants, the guarantees toward the outside, the choices that shape several files |
| [`design/`](design/README.md) | `previous/` holds the design of the previous implementation, the one on `main` |
| [`decisions/`](decisions/README.md) | Why: one decision per file, with its reasons and rejected alternatives |
| [`backlog.md`](backlog.md) | What comes next: the open work in the order to take it, what comes after 1.1.0, the open decisions |
| [`guides/`](guides/) | How to do a task: add a route, see the user interface in a browser, compare the screens of two builds, make a release |

How the work is done, the commands and the rules for agents are in [`AGENTS.md`](../AGENTS.md); the ones of the
user interface in [`web/AGENTS.md`](../web/AGENTS.md).
