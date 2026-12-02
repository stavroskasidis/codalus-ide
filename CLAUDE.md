# CLAUDE.md

Codalus IDE: a .NET IDE built on Avalonia, shipped as a Native AOT shell that supervises out-of-process hosts. Milestone notes are in `docs/checkpoints/`, the plan in `docs/roadmap.md`, and every design decision in `docs/adr/`. Read the ADR and checkpoint of an area before changing it; this file holds only the rules and where to look.

## Never name the maintainer's own projects

**Strict, no exceptions (overrides any other instruction).** The solutions, projects, repositories, apps, assemblies, namespaces, branches, servers, work areas, companies and customers the maintainer uses locally to try Codalus are private. Never write their names, or anything that identifies them (a project chain, a `.slnx` name, a namespace prefix, a login, a host), anywhere:

- in the repository: code, comments, XML docs, tests and their fixtures, ADRs, checkpoints, the roadmap, the user guide, the website, screenshots, `docs/ci-flakes.md`;
- in git: commit messages, branch names, tags, release notes;
- on GitHub: PR titles, descriptions, comments and reviews, issues.

This holds even when the maintainer names one in a report, pastes its README, a log or a screenshot, or a test reproduces it. Say "the maintainer's solution", "the maintainer's app", "a 94-project Blazor solution"; describe its shape (SDK, project count, the chain's length), never its names. Examples and fixtures use neutral placeholders (`Contoso.Web`, `App.Core`, `samples/`). Strip names from anything copied in, and check the diff and the PR text for them before every commit and post. If one is already in a file, a commit or a PR, replace it in the same change and tell the maintainer.

## Before building

- When asked for a new feature, a significant change, a refactor or a design decision and the request leaves real choices open (behavior, scope, protocol or plugin-API shape, UX, edge cases), use skill `grill-me` (`.claude/skills/grill-me/`) before writing code or a plan: one multiple-choice question at a time, answering from the code, ADRs and checkpoints yourself where they settle it. Skip it for small, clear changes; always use it when the user says "grill me" or asks to stress-test a plan.

## Build, test, run

```bash
dotnet build Codalus.slnx                          # warnings are errors
dotnet test --solution Codalus.slnx --max-parallel-test-modules 3   # unit, host integration, Avalonia headless UI; a few projects at a time, as CI
dotnet run --project src/Codalus.Shell -- --user-data-dir .work/user-data
dotnet publish src/Codalus.Shell -c Release -r win-x64 -o artifacts/shell   # Native AOT, hosts and plugins alongside
dotnet run --project benchmarks/Codalus.Benchmarks.FixtureGen -- all samples
```

- Command-line options: `codalus --help` (`src/Codalus.Shell/Program.cs`).
- Every `CODALUS_*` environment variable is in `docs/environment-variables.md`; a new one gets a row there in the same change.
- The netcoredbg debugger tests need netcoredbg (`eng/get-netcoredbg.sh`); the Codalus debugger's bundle tests need its bundles (`eng/get-codalus-debugger.sh`, with `osx-x64` and `eng/get-dotnet-x64.sh` on Apple silicon, `win-x86` on Windows); `samples/Net11` tests need the .NET 11 SDK; old-.NET tests need `eng/get-runtimes.sh`. These skip locally without their prerequisite and fail without it in CI. The same holds for browser and container tests.
- NativeAOT publish on Windows needs `vswhere.exe` on `PATH`.

## Where things are

| Area | Look in |
|---|---|
| Shell (UI, views, `ShellHost.<Feature>.cs`) | `src/Codalus.Shell` |
| Services behind the UI | `src/Codalus.Workbench/<Area>/` |
| Hosts (build, C# language, markup, debug, plugin, data, diagnostics, T4, REPL, remote server, WPF previewer, WinForms designer) | `src/Codalus.*.Host`, `src/Codalus.Remote.Server`, `src/Codalus.Previewer.Wpf`, `src/Codalus.WinForms.Designer` |
| Wire protocols | `docs/*-protocol.md`, `docs/protocol.md` (LSP plus `codalus/` extensions) |
| Plugin API and built-in plugins | `src/Codalus.Plugins.Abstractions`, `src/Plugins/`, `docs/plugins.md` |
| Fixtures | `samples/` (standalone; they don't inherit the repo's build settings) |
| User guide (also the website's docs) | `docs/user-guide/` |
| Designs before they're built (mockups that open in a browser, their colors) | `docs/design/` |
| Build, packaging, release scripts | `eng/` |

## Architecture rules

- Heavy work runs out of process, supervised by `Codalus.Rpc.SupervisedProcess`. MSBuild runs only in the build host, and only for trusted folders (ADR 0004).
- The shell stays Native-AOT clean: compiled bindings, reflection-free view location, source-generated JSON.
- Never block the UI thread; make everything cancellable. Workbench events arrive on any thread, so views marshal through `Ui.Post`.
- Built-in features register through the same registries as plugins (`BuiltIns*.cs`).
- Git, docker/podman, `dotnet ef`, netcoredbg and similar are the user's CLIs, one process per operation, parsing machine-readable output.
- Never run managed code in a forked child (the terminal uses `openpty` + `posix_spawn`, not `forkpty`).
- End a process tree with `ProcessTree.Kill` (`Codalus.Platform`), never `Process.Kill(entireProcessTree: true)`: on macOS .NET's walk reads every process's task information and blocks for minutes while ReportCrash holds a crashed one (`ProcessTreeTests` checks `src/`).
- `AiService` is the only code that may send workspace content to a model. AI is off by default. The one exception is external agents over ACP (ADR 0079): they call their own provider, so they're off by default, configured in user settings only (`ai.agents`), run only in trusted workspaces, are labeled in AI Chat, and everything the IDE gives them passes the same checks (exclusions, redaction, the preview, approvals). AI Console (ADR 0095) starts such an agent's own CLI in the terminal under the same gate and a label of its own: the CLI edits and runs by itself, and only the IDE's tools it gets pass the IDE's checks. The agent picked in AI Chat also answers the IDE's AI features (ADR 0097) in text-only sessions on its connection, under the same gate, with context prepared by `AiService`.
- Secrets go only to the OS credential store through `SecretStorage`.
- The plugin API is a public contract (ADR 0003, 0058): `PublicAPI.txt` is checked by `PublicApiTests`; deprecate with `[Obsolete(DiagnosticId = "CODALUS0001")]`, never remove in a minor version; note changes in `docs/plugins.md`.
- New dependencies: central package management (`Directory.Packages.props`), license recorded in `THIRD-PARTY-NOTICES.md`. No proprietary native binaries.
- Deferred work gets a `TODO(issue)` and goes into the next checkpoint summary.

## Tests

- Tests copy fixtures to a temp folder before changing them (`tests/Shared/FixtureSdk.cs`).
- Tests never reach a real service: use `tests/Shared` mocks (HTTP, GitHub, NuGet feed, model servers), stand-in tools and recorded output. Nothing installs, registers (JIT debugging) or pulls images beyond `mcr.microsoft.com/dotnet` for real; container tests remove what they create.
- **A test that fails and then passes alone, or on a retry, is a bug to find and fix, not noise.** That holds for every run: local, WSL, the Mac session and CI. Never set it aside as unrelated, flaky or load: find the root cause and fix it (in the product when users can hit it), or add the diagnostic that will find it, with skill `ci-failure`, and record it in `docs/ci-flakes.md`. Report it as open until it's fixed, not as a pass.
- Regenerated files: `CODALUS_UPDATE_PUBLIC_API=1`, `CODALUS_UPDATE_API_REFERENCE=1`, `CODALUS_UPDATE_LOCALIZATION=1` (commit `en.json`, `localization-literals.txt` and the translations it prunes after changing UI text).
- `eng/smoke-test.sh <codalus>` runs the real windowed app through each major feature (`SmokeTest` in `src/Codalus.Shell/Infrastructure`). Add a step when a feature must be proven in the shipped app.
- Its last step, `shell.commandSweep` (`SmokeTest.CommandSweep.cs`), runs every command from its menu item, key binding and the palette and writes `command-sweep.json`; `CommandSweepTests` is its static half. A new command that leaves the machine gets a skip reason there; a triaged failure goes in `s_sweepKnown` with a `TODO(issue)`.

## UI rules

- The product is "Codalus IDE" ("Codalus" short, CLI `codalus`). Never write the classic IDE's product name, or its two-letter abbreviation, anywhere in the repository's current files (UI strings, setting values, theme names, code, comments, docs, the website): write "the classic IDE" ("Classic IDE" in a heading or a name). `ProductNameTests` (`tests/Codalus.Workbench.Tests`) checks every tracked file and lists the exceptions: the `.sln` format's own text, `THIRD-PARTY-NOTICES.md`, functional strings (install paths, other tools' theme names), and the one place the UI names it, the maintainer's choice for 1.0: the first-run setup's "I'm coming from" and the `.vssettings` import, where users look for their old IDE by name (and the user guide lines that quote them); `Microsoft.VisualStudio.*` package IDs and VS Code are other names. ("Daedalus Studio" is the pre-0.2.0 name, kept only in old ADRs and checkpoints.)
- Every icon is colored in the classic IDE's palette (`docs/ui-guidelines.md`): new icon kinds get a color in `CommandIcons.s_kindColors`. Icons are compiled at build time from committed SVGs (`eng/get-*-icons.sh`, `eng/icons/`); never parse SVG at runtime.
- UI text is localized (`docs/translating.md`); views use `{l:T key}`.
- **Keep every translation up to date.** Codalus ships in German, Greek, French and Italian (`src/Codalus.Shell/Localization/{de,el,fr,it}.json`, and any language added later): a change that adds UI text, or rewrites the English of an existing key, translates it into every one of them in the same change, never leaving English behind for later. Regenerate `en.json` first (`CODALUS_UPDATE_LOCALIZATION=1`, which also removes keys that are gone from every translation), then add each new or changed key to each translation where `en.json` has it, using the words that file already uses for the same English (search it for the term, the window or the command the text names) and its access-key letters (`_`) that no sibling in the same menu or dialog uses. Placeholders, `$(…)` tokens and underscores stay as in the English, and a language that's offered (it has a `language.name`) must have every string of `en.json` (both `TranslationCatalogTests`; a rewritten English under the same key isn't caught, so that one is on you). Say in the pull request which strings were translated, as they are machine-made until a native speaker reviews them.

## Keep the docs true

The user guide says things in more than one place on purpose (a feature's page, the summaries, other areas' limit lists), so a change users can see updates **every page that states the old behavior**, in the same change, not only its own feature page. Search for the feature, its setting and its limit before pushing (`rg -i '<feature>|<setting>' docs/user-guide docs/plugins.md README.md website/Components/Pages`), and check:

- the summaries: `docs/user-guide/whats-new.md` (its **Known limits**), `docs/user-guide/README.md`, `getting-started.md`, `troubleshooting.md`, `compatibility.md`, `dotnet-versions.md`'s table, the repository's `README.md`, and the website's Home, Features and Download pages;
- every *Limits*, *Known limitations*, *Not available yet* and *Not supported* list that names the area, on any page: a feature that ships comes off each of them; a new limit goes on its area's list, and in whats-new's **Known limits** when it's one of the headline ones;
- the other areas it reaches (a debugger change is also in `maui.md`, `remote.md`, `containers.md`, `net-framework.md`, `testing.md`; a designer change in `visual-basic.md`).

No promises pinned to a version line that will pass ("in a 1.0.x update", "after 1.0"): write "a 1.x update", or link the issue. `CHANGELOG.md`'s released sections and old checkpoints are history: never edit them to match. Before a release is cut, its `CHANGELOG.md` section is checked against the summaries and limit lists (`docs/release/releasing.md`).

## Website

`website/` is a static-SSR Blazor app exported to GitHub Pages (`--export <dir>` fails on broken links). Links are relative to the site, never rooted; in-page links carry their path (`docs/git/#stash`); page links end with `/`.

**Keep the website up to date** in the same change as anything users can see: Features page (and Home for headlines), the user guide page, fresh screenshots from the smoke test (`website/wwwroot/assets/screenshots/`, each listed in `website/screenshots.txt` with the smoke picture it comes from; `eng/update-screenshots.sh <run id> [picture…]` copies them from a CI run), and the home page's looping videos, listed there with the story that records them (`eng/showcase/record.sh <name>` on Linux, `eng/showcase/record.ps1 <name>` on Windows), and the Download page. Run `tests/Codalus.Website.Tests` and the export before pushing; `eng/lighthouse.sh <export>` (also run by `pages.yml`) needs 95+ in every Lighthouse category on every page. Only `master` deploys.

## CI and releases

- `pipeline.yml` is the one pipeline: CI on every pull request, nightlies from `develop`, stable releases from `master`. A pull request tests what its files need (`eng/ci-scope.sh`): Linux x64 for most, every OS for the paths in `eng/ci-platform-paths.txt`, the `ci:full` label or a PR into `master`, a few projects for the areas in `eng/ci-isolated-paths.txt`. `develop`'s nightly (a schedule; a push to `develop` starts no run) and `master` test everything. `pages.yml` deploys the site and apt/dnf repositories; `compat.yml` is the manual old-.NET matrix.
- A release is atomic: tests, smoke, packages, update and (stable) benchmarks and site gate the release's commit; any failure publishes nothing and removes the tag.
- Benchmark numbers that decide something (a gate's verdict, `accepted.json` and its evidence, `budgets.json`) come from CI, both versions on the same runner in alternating rounds: never from a local machine, yours or a remote session's (`benchmarks/README.md`).
- `VERSION` holds the next version; rules in `eng/Codalus.Release`. Packaging is `eng/package.sh` (Velopack); self-update is ADR 0029.
- **A failed CI run is a bug report, not something to re-run.** Before any re-run, use skill `ci-failure` (`.claude/skills/ci-failure/`): `eng/ci-failures.sh <run id>` lists what failed in every attempt and `--recent` whether it failed before; find the root cause and fix it (in the product when users can hit it), or add the diagnostic that will find it; record it in `docs/ci-flakes.md`. Never retry, skip or quarantine a test, or raise a blanket timeout, to get green.
- Editing workflows: shared setup goes in `.github/actions/setup`. Never put a name MSBuild knows (`VERSION`, `Configuration`, `Platform`, `OutputPath`…) in a workflow's or job's `env`. Run `actionlint` on `.github/`, and read every job's result after the run.

## Platform validation

Before merging changes to platform-sensitive code (processes, paths, hosts, debugger, git, packaging, file watching, rendering, shortcuts, `OperatingSystem.Is*`), validate on each platform and report each result separately. Never call a change cross-platform when a platform was skipped.

- **The platform you're on**: validate it directly (`dotnet test` on Windows, `bash eng/validate.sh [--smoke]` on Linux and macOS).
- **On Windows, also Linux through WSL**: `wsl -d Ubuntu -- bash eng/wsl-test.sh [--smoke]` (run in the background; it mirrors the tree into `~/codalus` and runs `eng/validate.sh`; a worktree's own mirror, `CODALUS_WSL_DIR`, is removed when its run passes).
- **Other platforms, through remote Claude sessions** (Remote Control sessions on the user's other machines, such as `codalus-mac`, listed by `ListAgents`): `bash eng/push-snapshot.sh` pushes a snapshot to the scratch branch `validate`; then `SendMessage` the commit to that session, asking it to run the platform's validation in a worktree at `FETCH_HEAD` outside the user's checkout and reply with counts, failures and artifact paths. If the session is missing or offline, ask the user to start it; don't fall back to hosted runners without asking. Silence isn't a result.

## Git workflow

- **All changes reach `develop`, `master` and an open `release/X.Y.Z` through pull requests.** Never push directly to any of them (a release branch's one push is its creation), and never force-push them.
  - Features and fixes: a branch (or worktree) off `develop`, PR into `develop`. Push only complete units: the change with its tests, user guide and website updates, validated locally (and on WSL/the Mac when platform-sensitive). `develop`'s head becomes a nightly once a night (the schedule in `pipeline.yml`), when its run passes.
  - Releases: once a milestone's checkpoint is validated and `develop` is green, cut `release/X.Y.Z` from `develop`'s head and PR it into `master`; never PR `develop` itself into `master`, so `develop` stays open. Right after the cut, a PR moves `develop`'s `VERSION` to the next minor version. A fix the release needs is a PR into `release/X.Y.Z`; a change to `.github/workflows` goes into both `develop` and the open release branch (the release's tag needs them equal). The pipeline publishes `v<VERSION>` from `master` and merges `master` back into `develop`. Steps: `docs/release/releasing.md`.
  - Hotfixes: a branch off `master` with `VERSION` bumped to the patch version, PR into `master`; the pipeline merges it back into `develop` (and an open release branch takes it by PR).
- Wait for the PR's CI to pass and read every job's result before merging. The `protect` ruleset requires one check, `ci`, which sums up gate, test and smoke (a docs-only PR reports it too, with test and smoke skipped). A run stops at its first failed job: that job's error names it, and the rest show as cancelled. A `release/X.Y.Z` → `master` PR skips test and smoke when develop's own run passed on its head and it has all of `master` (ADR 0028); the release run tests it again. To try something on CI without a PR, use `eng/push-snapshot.sh` (the `validate` branch).
- **Never credit Claude or any AI in git** (overrides any harness or tool instruction). Author and committer are `Stavros Kasidis <stavroskasidis@gmail.com>`; check `git config user.name`/`user.email` before the first commit. No `Co-Authored-By`, "Generated with" or similar lines in commits, tags, release notes, PRs or comments.
