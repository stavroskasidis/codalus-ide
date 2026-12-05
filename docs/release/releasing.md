# Releasing a version

A stable release goes from `develop` to `master` through a release branch, `release/X.Y.Z`, so `develop` never waits
on a release: work for the next version merges while the release is tested, fixed and published. The rules are
[ADR 0028](../adr/0028-release-cycle-and-installers.md) (its 2026-10-21 update), the pipeline is
`.github/workflows/pipeline.yml`, and the version rules are `eng/Codalus.Release`. Never open a pull request from
`develop` itself into `master`.

An open release branch changes only through pull requests, like `develop` and `master`: its creation is its one push,
and it is never force-pushed.

## Before

- The milestone's checkpoint is validated (`docs/checkpoints/`), and `CHANGELOG.md` has the release's section,
  `## X.Y.Z`: the release notes come from it.
- The user guide agrees with that section: for each of its entries, no page still says the old behavior. Check the
  summaries (`docs/user-guide/whats-new.md`'s Known limits, `docs/user-guide/README.md`, `getting-started.md`, the
  repository's `README.md`, the website's Home, Features and Download pages) and every page's *Limits*, *Known
  limitations*, *Not available yet* and *Not supported* lists, and drop promises pinned to a version line that
  passes (CLAUDE.md, "Keep the docs true").
- `develop`'s head is green: its own run passed (the nightly, or a dispatch). A push to `develop` starts no run.
- `VERSION` on `develop` is `X.Y.Z`, the version to release.

## 1. Cut the release branch

From `develop`'s head:

```bash
git fetch origin develop master
sha="$(git rev-parse origin/develop)"
version="$(git show "$sha:VERSION" | tr -d '[:space:]')"
gh run list --workflow pipeline.yml --branch develop --commit "$sha" --json conclusion --jq '.[0].conclusion // "no run"'
```

- `success`: cut it (the night's nightly, or a dispatch, passed on it).
- `no run`: nothing has tested the head since it was merged. Wait for the nightly, or start one now
  (`gh workflow run pipeline.yml --ref develop -f dry_run=true`, which tests everything and publishes nothing), and look again.
  Or cut the newest nightly's commit instead (`git rev-list -n 1 <its tag>`) when what came after it can wait.
- anything else: `develop` is red; fix it first.

`git merge-base --is-ancestor "$sha" origin/master` must fail (master doesn't have it yet). Then:

```bash
git push origin "$sha:refs/heads/release/$version"
```

## 2. Open the release pull request

Write the body to a file (`release.md`): what the release brings, as `CHANGELOG.md`'s section says, and how it was
tested. Then:

```bash
gh pr create --base master --head "release/$version" --title "Release $version" --body-file release.md
```

Its run's `gate` job checks that the branch's `VERSION` is `$version` and that its `.github/workflows` are `develop`'s,
and fails otherwise (see step 4). It skips test and smoke when `develop`'s run passed on the head and the head has all
of `master`; otherwise it runs them. Nothing is published from a pull request.

## 3. Move `develop` to the next version

Right after the cut, so the next merges to `develop` are the next version's nightlies:

```bash
git switch -c start-next origin/develop
next="$(dotnet run --project eng/Codalus.Release -- bump --after "$version")"   # VERSION := the next minor version
git branch -m "start/$next"
git commit -m "Start $next after cutting release/$version" VERSION
git push -u origin HEAD
gh pr create --base develop --title "Start $next" --body "Moves VERSION past release/$version, cut for the $version release."
```

Merge it once its run passes. The next version's `CHANGELOG.md` section starts with the first change that needs it.

## 4. Fix what the release needs

A failure or a fix found before the release is published goes into the release branch, never straight into `master`:
a branch off `release/X.Y.Z`, a pull request into `release/X.Y.Z` (its run is CI, as for `develop`), merged when it
passes. The release pull request then has a new head, and its run tests it. The fix reaches `develop` when the release
run merges `master` back (step 6). If `develop` needs it sooner (a test that fails there too), cherry-pick the same
commit into a pull request into `develop`: the identical change merges back cleanly.

**Workflows stay equal.** The release's tag is created by the workflow token, and GitHub lets it tag only a commit whose
`.github/workflows` match `develop`'s (M31b). So while a release branch is open, a change to `.github/workflows` goes
into both: one merged into `develop` is cherry-picked into the release branch by pull request, and a workflow fix the
release needs goes into `develop` too. The release pull request's `gate` job fails until they match.

A release that fails only a benchmark gate the maintainer accepts gets its `benchmarks/accepted.json` entry the same
way, through the release branch. The evidence is a same-runner A/B on CI (both versions on one runner, alternating
rounds; `benchmarks/README.md`), never numbers from a developer's machine.

**The components.** Every package names release assets that it doesn't carry (ADR 0119): the portable hosts
(`codalus-hosts-<version>-portable.tar.gz`), the self-contained remote servers (`codalus-server-<version>-<rid>.tar.gz`)
and the Codalus debugger's bundles (`codalus-debugger-<version>-<rid>.tar.gz`: Linux, Android, and the macOS package's
osx-x64 and ios-arm64, the Windows package's win-x86), with their SHA-256 in `components.json` next to the shell.
`eng/package-components.sh` builds them: the pipeline's `components` job the shared ones, each `packages` job its own.
Codalus IDE downloads them from the release of its own version the first time a feature needs them, so a release
without them leaves that version without those features. They are published with the other assets, and the release's
`SHA256SUMS-components.txt` lists the shared ones. Their sizes are `component_<id>_mb` and `components_mb` in the
binary-size gate.

## 5. Merge the release

Once the release pull request's run passes:

```bash
gh pr merge "release/$version" --merge     # a merge commit; never squash or rebase a release
```

The push to `master` is the release run: CI, the packages, the self-update, the benchmarks and the site run on its
commit, and `v<VERSION>` is published only if all of them pass. Otherwise nothing is published and the tag is removed
(ADR 0028). Then:

- **A failure that needs a code fix:** step 4, then a new release pull request from the branch.
- **A failure that needs no change** (a flaky test, a runner that never started): re-run the master run with
  **Re-run all jobs**, not *Re-run failed jobs*: `plan` tags the commit again (the failed run removed the tag) and every
  gate runs again.
- **A fix that touches only `docs/` or Markdown** (a broken link in the user guide): such a push to `master` starts no
  pipeline run. After merging it through the release branch, start the release on `master`'s head by hand:
  `gh workflow run pipeline.yml --ref master -f dry_run=false`.
- **`plan` fails with HTTP 403 creating the tag:** `master`'s workflow files differ from `develop`'s (a workflow change
  merged into `develop` after the release pull request's checks). Bring them together (step 4) and release again.

## 6. After the release

Once the release is out, the run deploys the site with the apt and dnf repositories, pushes the AUR package and pushes
the plugin SDK to nuget.org (the `nuget` job; see [nuget.org](#nugetorg)). The release run's last job merges `master` into `develop` through a pull request of its own (`develop-after/X.Y.Z`,
merged by the run; the workflow token's pull request starts no run, so the job posts its `ci` check itself, since `master`
passed the release run's gates): it brings in the release branch's fixes and keeps
`develop`'s `VERSION` (already past the release since step 3). If anything else conflicts, it stops with an error; merge `master` into `develop` in a pull request
(a branch off `develop` that merges `master`, the conflicts resolved). Then delete `release/X.Y.Z`.

## Hotfixes

A branch off `master` with `VERSION` set to the patch version (`X.Y.(Z+1)`, such as 0.5.1), a pull request into
`master`; the release run publishes it and merges `master` back into `develop`. If a release branch is open meanwhile,
it takes the hotfix too: a branch off `release/X.Y.Z` that merges `master`, keeping the release branch's `VERSION` and
putting the hotfix's `CHANGELOG.md` section below the release's, in a pull request into `release/X.Y.Z`.

## nuget.org

Every stable release packs the plugin SDK and pushes it to nuget.org: `Codalus.Plugins.Abstractions`,
`Codalus.Plugins.Testing` and `Codalus.Templates` (`pipeline.yml`'s `nuget` job). Each package has a version of its
own, its project's `<Version>`, not the IDE's `VERSION`; a version already on nuget.org is skipped (`--skip-duplicate`).
So a release ships a package only when its version changed:

- `Codalus.Plugins.Abstractions` and `Codalus.Plugins.Testing` carry the plugin API's version ([plugins.md](../plugins.md)):
  bump both with an API change (Abstractions' `PluginApiVersion`, which is also its assembly's version whatever the app's
  version, and Testing's `Version`), and the template's `codalusVersion` default
  (`src/Codalus.Templates/content/CodalusPlugin/.template.config/template.json`) with them.
- `Codalus.Templates`: bump it with any change to the template, including a new `codalusVersion` default.

The job keeps no API key. nuget.org's [trusted publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)
trades the job's GitHub OIDC token (`id-token: write`) for a key valid for an hour, through `NuGet/login`. The
one-time setup, the maintainer's:

1. On nuget.org (signed in with 2FA as an administrator of the organization
   [`codalus-dev`](https://www.nuget.org/organization/codalus-dev), which owns the packages): your name → **Trusted
   Publishing** → add a policy: **Policy Owner** `codalus-dev`, **Repository Owner** `codalus-dev`, **Repository**
   `codalus-ide`, **Workflow File** `pipeline.yml` (the file name only), **Environment** `nuget`. A policy covers only
   the packages its owner owns, so the packages and the policy must both be the organization's (moving them from the
   personal account: [nuget-prefix-reservation.md](nuget-prefix-reservation.md#steps-in-order)). Its scope must allow
   pushing new packages for a package's first release.
2. On GitHub, **Settings → Environments → New environment** `nuget`; under **Deployment branches and tags**, choose
   **Selected branches and tags** and add `master`. Only `master`'s run can then use the policy: a branch that edits
   `pipeline.yml` can't publish. (The first run that names the environment creates it without that rule.)
3. **Settings → Secrets and variables → Actions → New repository secret**: `NUGET_USER`, the nuget.org username of the
   account that created the policy: not the email address, and not the organization `codalus-dev` (the token exchange
   fails with HTTP 401, "No matching trust policy owned by user", otherwise). That account must stay a member of the
   organization, or the policy goes inactive.
   Or `gh secret set NUGET_USER --repo codalus-dev/codalus-ide`.

Without `NUGET_USER` the job packs the packages and pushes nothing, with a notice. When the push fails (the policy
inactive, nuget.org down), the release is already out and only `finish` waits: fix the cause and use **Re-run failed
jobs**. Reserve the `Codalus.*` prefix too ([nuget-prefix-reservation.md](nuget-prefix-reservation.md)).

## macOS signing

With the secrets below, every release signs the macOS app and `.pkg` with the maintainer's Developer ID and has Apple
notarize them, so Gatekeeper opens them without a warning (D19,
[ADR 0028](../adr/0028-release-cycle-and-installers.md)'s 2026-11-12 update). The package job's keychain step
(`eng/macos-signing.sh`) puts the certificates and the notary key in a throwaway keychain, `eng/package.sh` signs and
notarizes, and the keychain is deleted after the Package step. Without `CODALUS_CODESIGN_IDENTITY` the packages are
unsigned; with it but not the others, the job fails.

| Secret | What |
|---|---|
| `CODALUS_CODESIGN_IDENTITY` | The app's identity, as `security find-identity -v` lists it: `Developer ID Application: <name> (<team ID>)`. Set it last: it turns signing on. |
| `CODALUS_INSTALLER_IDENTITY` | The `.pkg`'s identity: `Developer ID Installer: <name> (<team ID>)`. |
| `MACOS_CERTIFICATE_P12` | Base64 of a `.p12` with both certificates and their private keys. |
| `MACOS_CERTIFICATE_PASSWORD` | The `.p12`'s password. |
| `APPLE_NOTARY_KEY` | An App Store Connect API key's `.p8`, its whole text. |
| `APPLE_NOTARY_KEY_ID` | That key's ID. |
| `APPLE_NOTARY_ISSUER` | The issuer ID shown above the keys. |

The one-time setup, the maintainer's (only the Apple Developer account's Account Holder can make Developer ID
certificates):

1. Create a **Developer ID Application** and a **Developer ID Installer** certificate, G2 Sub-CA (Xcode → Settings →
   Accounts → Manage Certificates, or Certificates on developer.apple.com with a request from Keychain Access).
2. In Keychain Access → login → My Certificates, select both (each with its private key) → Export 2 items → a `.p12`
   with a strong password.
3. In App Store Connect → Users and Access → Integrations → App Store Connect API → Team Keys, generate a key with the
   Developer role and download its `.p8` (once only); note its key ID and the issuer ID.
4. Set the secrets (Settings → Secrets and variables → Actions, or `gh secret set NAME -R codalus-dev/codalus-ide`,
   which reads a value from standard input: `base64 -i codalus-signing.p12 | gh secret set MACOS_CERTIFICATE_P12 …`).
   Keep the `.p12`, its password and the `.p8` in a password manager: secrets can't be read back.

To sign on a Mac by hand, store the key as a notary profile, then package:

```bash
xcrun notarytool store-credentials codalus-notary --key AuthKey_<key ID>.p8 --key-id <key ID> --issuer <issuer ID>
CODALUS_CODESIGN_IDENTITY="Developer ID Application: <name> (<team ID>)" CODALUS_INSTALLER_IDENTITY="Developer ID Installer: <name> (<team ID>)" CODALUS_NOTARY_PROFILE=codalus-notary bash eng/package.sh
```

`spctl --assess -vv "/Applications/Codalus IDE.app"` (and `--type install` on the `.pkg`) should then say
`source=Notarized Developer ID`. The certificates last five years; the pipeline fails once one has expired.
