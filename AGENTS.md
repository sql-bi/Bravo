# AGENTS.md

Operating instructions for agents working in this repository.

## What Bravo is

Bravo for Power BI is a free, open-source Windows desktop application for people who build Power BI models. It
analyzes the size of a model, formats DAX measures, creates a Date table with time intelligence measures, and
exports data to Excel and CSV files.

The application has two parts:

- The host, `Bravo.exe`, is a .NET 10 Windows Forms application. It displays the web UI in a WebView2 control
  and serves an HTTP API to it on the loopback address. Its projects are in `src/`, and their tests are in
  `tests/`.
- The web UI, in `web/`, is TypeScript code that communicates with the host only through that API.

`policies/` contains the administrative templates that administrators import to manage Bravo with Group Policy.

## Read first

| Document | Content |
| --- | --- |
| [docs/design/README.md](docs/design/README.md) | The projects and their dependency rules, and the modules with their design documents. Read it, along with the document for the module, before you change a module |

The code shows what the system does. The design document for a module explains what the module is for, the
rules it follows, and how it works at a high level.

## Commands

Run these commands from the repository root. They require the .NET SDK version specified in `global.json`. The
build treats warnings as errors.

| Task | Command |
| --- | --- |
| Restore the packages exactly as recorded in the lock files | `dotnet restore Bravo.slnx --locked-mode` |
| Build | `dotnet build Bravo.slnx -c Release` |
| Run the application | `dotnet run --project src/Bravo.Desktop -c Release` |
| Test | `dotnet test --solution Bravo.slnx -c Release` |
| Test one class | `dotnet test --project tests/<project> -c Release --filter-class <namespace>.<class>` |
| Test one method | `dotnet test --project tests/<project> -c Release --filter-method <namespace>.<class>.<method>` |
| Update the lock files after a package change | `dotnet restore Bravo.slnx`, then commit each changed `packages.lock.json` |

The tests use xUnit v3 on Microsoft.Testing.Platform, the `dotnet test` mode that `global.json` selects. Its
options differ from those of VSTest. Pass the solution with `--solution`, or a single test project with
`--project`. If a test project runs no tests, for example because a filter matches nothing in it, the run fails
with exit code 8. For this reason, use `--project` when you filter.

### Continuous integration

The CI workflow is `.github/workflows/ci.yml`, which specifies the branches and pull requests it runs on.

| Task | Command |
| --- | --- |
| List the runs for a branch | `gh run list --branch <branch>` |
| Wait for a run to finish | `gh run watch <run id> --exit-status` |
| View the logs of the failed steps | `gh run view <run id> --log-failed` |
| Check the NuGet packages the way the `audit` job does | `dotnet restore Bravo.slnx --force -p:AuditPipeline=true` |

The runs are also publicly available at <https://github.com/sql-bi/Bravo/actions>.
