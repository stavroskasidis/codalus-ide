# 0119. Components downloaded on first use

- **Status:** accepted (2026-12-05; issue #663 and the maintainer's answers: everything in `remote/` but the framework-dependent server; ask once per feature, with a setting to always or never download; an offline layout and the import of an asset downloaded by hand for air-gapped machines; an update downloads the new version's parts before its restart; one job builds them for every package; one part per platform; the self-contained server falls back to the framework-dependent one; a publish carries them only when asked; their sizes gated; the debugger's x64 and 32-bit builds moved onto the same mechanism)
- **Date:** 2026-12-05
- **Deciders:** maintainer
- **Builds on:** ADR 0029 (self-update), ADR 0050 (remote development), ADR 0061 (components and offline layouts), ADR 0094 (the Codalus debugger, its first on-demand bundles), ADR 0116 and 0117 (Android and iOS), issue #596 (the portable hosts)
- **Amends:** ADR 0061 ("remote server bundles ship with the IDE, so they need no layout"), ADR 0050 (the self-contained server ships in every install), ADR 0094, 0116 and 0117 (the debugger's bundles ship next to the shell)

## Context

Every release since 0.12.0 accepted a larger package. On Linux the shell's folder grew from 232.7 MB at 0.12.0 to 355.5 MB at 1.2.0 (178.9 MB zipped), and the growth was in `remote/`, which only some users need. In a 1.3.0 nightly's Linux x64 package, `remote/` is 133 of about 420 MB:

| Part | Size (zipped) | Who uses it |
|---|---|---|
| `remote/hosts/`, the build, C#, markup and plugin hosts built portable (#596) | 45 MB (16 MB) | a remote window to another platform: from Windows, every one |
| `remote/linux-x64/`, `linux-arm64/`: the self-contained server, and the Codalus debugger's bundle (M58b) | 59 MB (41 MB) | remote windows and remote debugging; the server only where the target has no .NET |
| `remote/android-x64/`, `android-arm64/`: the debugger for CoreCLR apps on Android (ADR 0116) | 31 MB (30 MB) | Android debugging |
| `remote/ios-arm64/`: the in-app debugger for iPhones and iPads (ADR 0117), macOS only | a few MB | iOS debugging |

The built-in plugins are 13 MB, nearly all the test platform, which most .NET users need: they stay. The mechanism already existed for two parts: the debugger's osx-x64 and win-x86 builds were release assets that a package named with their SHA-256 (`debughost/debugger-components.json`), downloaded after a question.

## Decision

**What moves.** Everything in `remote/` but `remote/server/`, the framework-dependent server (0.2 MB). Each part is one component per platform, so a feature downloads only what it uses:

| Id | Asset | Top folder |
|---|---|---|
| `remote-hosts` | `codalus-hosts-<version>-portable.tar.gz` | `hosts/` (`buildhost/`, `lshost/`, `markuphost/`, `pluginhost/`) |
| `server-linux-x64`, `server-linux-arm64` | `codalus-server-<version>-<rid>.tar.gz` | `codalus-server/` |
| `debugger-<rid>` for `linux-x64`, `linux-arm64`, `android-x64`, `android-arm64`, `ios-arm64`, `osx-x64`, `win-x86` | `codalus-debugger-<version>-<rid>.tar.gz` | `codalus-debugger/` (with `bundle.id`; iOS: `CodalusDebugger.framework`) |

**The index.** A package's `components.json`, next to the shell, lists each part's id, asset, SHA-256, size and URL (the release of the package's own version). `ComponentDownloads` (workbench `Components/`) reads it. It replaces `debughost/debugger-components.json`; `DebuggerComponents` keeps its API over it for the two local builds.

**Downloading.** A part is downloaded the first time a feature needs it, checked against the index's SHA-256, and unpacked into `<cache>/codalus-components/<asset>/`. The folder is moved into place last, so a half-unpacked part is never used, and it holds `.codalus-version`.
- **One question per feature.** A feature asks for every part it needs at once (`EnsureAsync(ids, purpose)`): "Opening WSL: Ubuntu needs the remote server for linux-x64 and the build, C#, markup and plugin hosts for other platforms (23 MB)…", with **Download**, **Always Download** and **Cancel**.
- **`components.download`** (`ask`, `always` or `never`; Options → Environment → Components) answers the question for every part. **Always Download** sets it to `always`.
- **Where each looks first.** An install that has the part next to the shell (`remote/…`) uses it. Then come the variable (`CODALUS_DEBUGGER_<PLATFORM>`), a source checkout's `.work/`, and a part already downloaded. Only then is the user asked.

**Without the part** (declined, `never`, offline, or a release that no longer exists):
- **The server:** the framework-dependent `remote/server/`, which runs where the target has the server's .NET. The connection log says so.
- **The portable hosts:** the window opens with files and the terminal, but the bundle carries no hosts, so projects don't load. A warning says why and points to Tools → Components. The ReadyToRun hosts aren't sent, since .NET refuses them on another platform.
- **The Linux debugger bundle:** netcoredbg debugs there, as it did on a platform without a bundle.
- **The Android, iOS, x64 and 32-bit debuggers:** the session doesn't start, and says what it needs.

**Offline.** Tools → Components lists every part with its version, size and state, and has two routes onto an air-gapped machine:
- **Export/Import Offline Layout** (ADR 0061). A layout holds the parts as the cache does, and import takes those of the same version.
- **Import Downloaded Component…** takes an asset downloaded by hand from the version's release page. It matches the asset by its SHA-256 to a part of this install's index, whatever the file is called, and refuses another version's.

`CODALUS_COMPONENTS_SOURCE` names a folder of assets to take parts from before the release is asked. CI uses it, and so can a share on a locked-down network.

**Self-update.** Once Velopack has downloaded an update, before **Restart to update** is offered (`UpdateService.BeforeReady`):
- the new version's `components.json` is read from the downloaded full package, which Velopack checked against the signed feed (`IUpdateBackend.DownloadedPackage`);
- the new version's builds of the parts downloaded for this version are downloaded, without a question (the user agreed to them before). A part that fails is left for its first use, and the update is offered either way.

The new version removes the older versions' folders at its start (`RemoveOlderVersions`): those whose `.codalus-version` is older. A newer one's stays, since two installs may share the cache. Portable and system-package installs don't update themselves: their parts are downloaded again at first use after an update.

**Building them.**
- `eng/package-components.sh <version> <out> <id>…` builds any part. It writes the assets and a `components.jsonl` line for each.
- The pipeline's **components** job builds the shared parts once on Linux: the hosts, both servers, and the Linux and Android debugger bundles. It uploads them as `packages-components`, so publish releases them with the packages.
- Each **packages** job needs it. `eng/package.sh` writes its index into `components.json` (`CODALUS_COMPONENTS`) together with the package's own parts: osx-x64 and ios-arm64 on macOS, win-x86 on Windows. A release in CI without the shared index fails.
- The packages' own smoke test takes the parts from `CODALUS_COMPONENTS_SOURCE`, since the release isn't out yet.

**Publishing.** `dotnet publish src/Codalus.Shell` no longer builds these parts. `-p:CodalusRemoteParts=true` builds them into `remote/` as before; each list (`CodalusServerRids`, `CodalusAndroidDebuggerRids`, `CodalusIosDebugger`, `CodalusPortableHosts`) can also be given on its own. CI's smoke job turns it on, so the smoke test runs the parts its commit builds. A local build without them uses `.work/` (`eng/get-codalus-debugger.sh`) or the framework-dependent server, as before.

**Sizes.** `binary-size` reports `component_<id>_mb` for each part (compressed, as downloaded) and `components_mb`, their sum. The benchmarks job builds them (`CODALUS_BENCH_COMPONENTS_DIR`). They are gated like the package's own sizes, and `shell_mb` and `shell_zip_mb` go down in `benchmarks/accepted.json`.

## Consequences

- Every package is about 130 MB smaller on disk and about 86 MB smaller zipped (Linux; on Windows and macOS about the same). The first remote window to another platform, the first remote debug session, and the first Android or iOS debug session download what they use, once per version.
- An air-gapped machine needs a layout or the release's assets of its exact version, as it already did for Node.js and the web language servers. A version's parts are on its release page, next to its packages.
- A nightly's release is deleted after 14 newer ones. A portable nightly that old can't download its parts, and the question's failure says so; updating fixes it. Self-updating installs download them before each update's restart.
- An update downloads, on top of its package, the parts this install has: up to about 90 MB more for a user of every remote feature.
- A release has more assets, and its packages' smoke test depends on the components job.
- `TODO(issue)`: the built-in plugins stay in the package. The test platform (13 MB) is the only large one, and most .NET users need it; splitting areas into their own repositories with their own release cycle is left for when one has one.
