# Contributing

Thanks for your interest in Codalus IDE. The MVP (milestones M0–M7) is done, and later work follows the [roadmap](docs/roadmap.md). These guidelines describe how changes get in.

## Ground rules

- **License.** Contributions are accepted under the MIT license. You certify that you have the right to submit them (the [Developer Certificate of Origin](https://developercertificate.org/)); sign off your commits with `git commit -s`. The rule is for outside contributions: the maintainer's own commits don't carry a sign-off (the maintainer's choice of 2026-11-27).
- **Dependencies.** Every new dependency must use an OSI-approved license compatible with MIT. Check the license before adding a package, and record it in `THIRD-PARTY-NOTICES.md` in the same change. If a license is ambiguous, ask in the issue before opening a pull request.
- **No Microsoft-proprietary components.** That rules out vsdbg, the C# Dev Kit, and the classic IDE's branding or logos in the product. Windows-only UI technologies (WinForms, WPF, WinUI) are out of scope.
- **No telemetry that is on by default.** Crash reports stay on the user's machine and are opt-in. A process the IDE starts for itself (a host, `dotnet watch`, a build) goes through `ToolTelemetry` (`Codalus.Platform`, ADR 0098), so the tools' own telemetry is off; `ToolTelemetryTests` fails a new process start that doesn't, unless it's listed with why.
- **Performance budgets are enforced** (`benchmarks/budgets.json`, ADR 0002). A change that regresses a budget needs a justification in its description.
- **Conduct.** Everyone taking part follows the [Code of Conduct](CODE_OF_CONDUCT.md). Report security problems privately, as described in [SECURITY.md](SECURITY.md).

## Workflow

1. Open an issue first for anything bigger than a small fix, so the approach can be agreed on before you write code.
2. For significant decisions, write an ADR (`docs/adr/NNNN-title.md`, from `0000-template.md`) before the code.
3. Fork, branch, and open a pull request against `develop`. CI builds and tests on Windows, macOS and Linux for every pull request; it must be green.
4. Keep changes covered by tests: unit tests, integration tests against the `samples/` fixtures, and headless UI tests where the UI stack allows them.
5. Never block the UI thread. All I/O and analysis is asynchronous and cancellable, and long operations report progress.
6. No silent stubs. If you defer something, leave a `TODO(issue)` that names the tracking issue.
7. The plugin API (`Codalus.Plugins.Abstractions`) is a public contract: changes follow the versioning policy of ADR 0003 and ADR 0058 and go into the changelog in `docs/plugins.md`.

## Building

See the README and `CLAUDE.md` for commands. `eng/get-netcoredbg.sh` fetches the debugger for the debugging tests, and git must be on the `PATH` for the Git tests.

The scripts in `eng/` turn off the telemetry of the tools a build runs (`eng/telemetry-optout.sh`: the .NET SDK's, Avalonia's build task's, Microsoft.Testing.Platform's and `dotnet-svcutil`'s). For a build outside them, set the same variables first:

```bash
. eng/telemetry-optout.sh
```

On Windows (PowerShell): `$env:DOTNET_CLI_TELEMETRY_OPTOUT=1; $env:AVALONIA_TELEMETRY_OPTOUT=1; $env:TESTINGPLATFORM_TELEMETRY_OPTOUT=1; $env:DOTNET_SVCUTIL_TELEMETRY_OPTOUT=1`.

## Code style

`.editorconfig` is authoritative, and builds treat warnings as errors. C# uses file-scoped namespaces, `_camelCase` private fields, `s_camelCase` private statics, and `CancellationToken` on every async API. The shell must stay Native-AOT clean: use compiled bindings and source-generated JSON.

## Translating

Translations need no build: [Translating Codalus IDE](docs/translating.md) explains the catalogues, how a translation reaches the repository (hosted Weblate, or a pull request until it is set up) and the checks it passes. When you change UI text, run the shell tests with `CODALUS_UPDATE_LOCALIZATION=1` and commit the regenerated `en.json`.
