# AGENTS.md

Operating instructions for agents working in this repository.

## Status

Bravo for Power BI is being redesigned on this branch, `develop-vnext`, toward version 1.1.0. Take the next
item from [docs/backlog.md](docs/backlog.md).

Version 1.1.0 is a redesign, not a feature release: it keeps the 1.0.x features and adds none. The host runs
on .NET 10. The web UI stays in TypeScript and changes only where the new API requires it. Manage Calendars and
a cross-platform shell are out of scope.

The previous implementation (the .NET host, its tests and its installer) is not on this branch. It stays on
`main` and is the reference for current behavior: read it with `git show main:<path>`. Do not use its
structure as a model.

## Read first

| Document | Content |
| --- | --- |
| [docs/backlog.md](docs/backlog.md) | Open work in the order to take it, what comes after 1.1.0, and open decisions |
| [docs/architecture.md](docs/architecture.md) | Components and their dependency rules, invariants, the guarantees that 1.0.x users and other programs rely on, and decisions that span several files. Read it before changing a component boundary or anything it names |
| [docs/guides/add-a-route.md](docs/guides/add-a-route.md) | How to add a route to the HTTP API, and the conventions every route follows |
| [web/AGENTS.md](web/AGENTS.md) | The web UI: commands, rules and tests |

The code documents what the system does. The reason for a choice is in a comment next to the code it explains.
`docs/architecture.md` holds only what no single file can show.

## How the work is done on this branch

- Each component is implemented on a work branch, reviewed there by the maintainer, and only then merged into
  `develop-vnext`:
  1. Only one work branch is open at a time. Name it `vnext/<backlog id>-<slug>`, for example
     `vnext/b-2-release`, and create it from the tip of `develop-vnext`.
  2. The work branch never tracks `develop-vnext`. Publish it with `git push -u origin <branch>` and check its
     upstream before any other push.
  3. The maintainer reviews `develop-vnext...<branch>`. Review fixes are further commits on the same branch.
  4. Once the maintainer accepts the branch, fast-forward `develop-vnext` to its tip (`git merge --ff-only`)
     and push it. Then delete the work branch locally and on the remote. Delete a rejected branch too.
- A change with no implementation, such as a backlog update, goes directly to `develop-vnext`, but not while a
  work branch is open: a fast-forward needs `develop-vnext` to stay where it is. If `develop-vnext` moved
  anyway, cherry-pick the work branch's commits onto it in order.
- No pull requests. Never commit to `main`. Never force-push.
- One logical change per commit. Write the message in English and follow Conventional Commits.
- Build and tests must pass before a push. CI runs on every push to `develop-vnext` and to a work branch. Fix
  a red CI before doing anything else.
- Do not implement a component until the maintainer has accepted its design. The cycle:
  1. Gather the requirements from the behavior on `main` and the open issues.
  2. Study how well-known, well-engineered projects and the official documentation solve the problem.
  3. Propose two or three options with a recommendation.
  4. The maintainer decides in the session. Record the reasons with the implementation: in comments next to
     the code, in `docs/architecture.md` when they span several files, and in the commit message for the
     options that were compared.
  5. Implement the component with its tests.
  6. Report what was proven and what must be checked by hand.
  7. The maintainer reviews the work branch, and then it is integrated.
- Only one component is in progress at a time. Features do not change: put an idea for a new one under `Later`
  in the backlog.
- At the end of a session, nothing stays only on the local machine.
- A change that makes a comment, or a statement in `docs/architecture.md` or `docs/backlog.md`, false updates
  that text in the same commit. Do not add to a document what the code already shows.
- Do not add or change a rule in this file unless the maintainer asks for it.

## Code

New code follows these rules, in order of precedence:

1. The four guarantees for 1.0.x users. They hold whatever a component decides:
   - A 1.0.x installation learns about 1.1.0 through the update feed it reads today.
   - 1.1.0 installs over 1.0.14 without a manual uninstall.
   - The user's settings survive the upgrade.
   - Policies that administrators have already deployed keep their effect.

   [docs/architecture.md](docs/architecture.md#guarantees-toward-the-outside) says what each one depends on
   and which test pins it.
2. `.editorconfig` and the analyzers, for everything they cover. Editors apply `.editorconfig`; agent file
   tools do not. Write `.cs` files as UTF-8 with a BOM and CRLF line endings: any other encoding or line ending
   shows the whole file as changed.
3. The Microsoft [.NET design guidelines](https://learn.microsoft.com/dotnet/standard/design-guidelines/) for
   names and API design.

## Commands

Run these commands from the repository root. They need the .NET SDK version that `global.json` names.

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

### Run the application

| Task | Command |
| --- | --- |
| Run the application | `dotnet run --project src/Bravo.Desktop -c Release` |
| Run it the way the external tool registration does | `dotnet run --project src/Bravo.Desktop -c Release -- --server=localhost:12345 --database=db` |
| Start the built executable | `artifacts/bin/Bravo.Desktop/release/Bravo.exe` |

### API

| Task | Command |
| --- | --- |
| Regenerate the OpenAPI document after an API change | `dotnet test --project tests/Bravo.Api.Tests -c Release --explicit only` |

### Installer

| Task | Command |
| --- | --- |
| Build the four packages into `artifacts/installer/en-US` | `dotnet build installer/Bravo.Installer.wixproj -c Release -t:BuildPackages` |
| Build one package | `dotnet build installer/Bravo.Installer.wixproj -c Release -t:BuildPackage -p:BravoScope=perUser -p:BravoSelfContained=false` |
| Build the six release files, unsigned | `dotnet build installer/Bravo.Installer.wixproj -c Release -t:BuildRelease` |
| Read the build version | `pwsh installer/Get-BuildVersion.ps1` |

### Release

| Task | Command |
| --- | --- |
| Test the release functions | `pwsh release/tests/Test-Release.ps1` |
| Start a release from a branch | `gh workflow run release.yml --ref <branch>` |
| Do a dry run that publishes nothing | `gh workflow run release.yml --ref <branch> -f dry-run=true` |

A release run creates a draft and publishes nothing. Its summary lists what the maintainer still has to do by
hand.

### Continuous integration

| Task | Command |
| --- | --- |
| List a branch's runs | `gh run list --branch <branch>` |
| Wait for a run to finish | `gh run watch <run id> --exit-status` |
| Read the log of the failed steps | `gh run view <run id> --log-failed` |
| Check the NuGet packages the way the `audit` job does | `dotnet restore Bravo.slnx --force -p:AuditPipeline=true` |
| Check the npm packages the way the `audit` job does, in `web/` | `npm audit --omit=dev`, then `npm audit` |

The runs are also public at <https://github.com/sql-bi/Bravo/actions>.

The web UI commands are in [web/AGENTS.md](web/AGENTS.md).
