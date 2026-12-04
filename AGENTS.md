# AGENTS.md

Operating instructions for agents working in this repository.

## What Bravo is

Bravo for Power BI is a free, open-source Windows desktop application for people who build Power BI models. It
analyzes the size of a model, formats DAX measures, creates a Date table with time intelligence measures, and
exports data to Excel and CSV files.

The application has two parts:

- The host, `Bravo.exe`: a .NET 10 Windows Forms application that shows the web UI in a WebView2 control and
  serves it an HTTP API on the loopback address. Its projects are under `src/` and their tests under `tests/`.
- The web UI, under `web/`: TypeScript that reaches the host only through that API.

`policies/` holds the administrative templates that administrators import to manage Bravo with Group Policy.

## Read first

| Document | Content |
| --- | --- |
| [docs/design/README.md](docs/design/README.md) | The projects and their dependency rules, and the modules with the design document of each. Read it, and the module's own document, before changing a module |

The code shows what the system does. A module's design document says what the module is for, the rules it
follows and how it works at a high level.

## Design before code

No component is implemented until the maintainer has accepted its design.

1. Gather the requirements from the current behavior and the open issues.
2. Find the closest thing Microsoft has built, in the .NET libraries, ASP.NET Core, Windows Forms, the Windows
   App SDK or Microsoft Learn. Start from its shape and its vocabulary.
3. Propose two or three options with a recommendation. For the recommended option, list the public types and
   members, each with the Microsoft precedent for its name.
4. The maintainer decides.
5. Implement the component with its tests, then write or update its document in `docs/design/`.
6. Report what the tests prove and what must be checked by hand.

## Code

New code follows these rules, in order of precedence:

1. `.editorconfig` and the analyzers, for everything they cover. Editors apply `.editorconfig`; agent file
   tools do not. Write `.cs` files as UTF-8 with a BOM and CRLF line endings: any other encoding or line ending
   shows the whole file as changed.
2. The Microsoft [.NET design guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/) for
   names and API design.

A comment says only what keeps a reader from misreading the lines next to it. The reason for a design choice
belongs in the module's document in `docs/design/`.

## Changes

- One logical change per commit. Write the message in English and follow Conventional Commits.
- The build and the tests pass before a push.
- A change that makes a comment or a statement in `docs/` false corrects that text in the same commit.
- Do not add or change a rule in this file unless the maintainer asks for it.

## Commands

Run these commands from the repository root. They need the .NET SDK version that `global.json` names. The
build treats warnings as errors.

| Task | Command |
| --- | --- |
| Restore packages exactly as the lock files record them | `dotnet restore Bravo.slnx --locked-mode` |
| Build | `dotnet build Bravo.slnx -c Release` |
| Test | `dotnet test --solution Bravo.slnx -c Release` |
| Test one class | `dotnet test --solution Bravo.slnx -c Release --filter-class <namespace>.<class>` |
| Test one method | `dotnet test --solution Bravo.slnx -c Release --filter-method <namespace>.<class>.<method>` |
| Update the lock files after a package change | `dotnet restore Bravo.slnx`, then commit each changed `packages.lock.json` |

The tests use xUnit v3 on Microsoft.Testing.Platform, the `dotnet test` mode that `global.json` selects. Its
options differ from VSTest: pass the solution with `--solution`, and a run in which no test ran, such as a
filter that matches nothing, fails with exit code 8.

### Continuous integration

CI is `.github/workflows/ci.yml`, which names the branches and pull requests it runs on.

| Task | Command |
| --- | --- |
| List a branch's runs | `gh run list --branch <branch>` |
| Wait for a run to finish | `gh run watch <run id> --exit-status` |
| Read the log of the failed steps | `gh run view <run id> --log-failed` |
| Check the NuGet packages the way the `audit` job does | `dotnet restore Bravo.slnx --force -p:AuditPipeline=true` |

The runs are also public at <https://github.com/sql-bi/Bravo/actions>.
