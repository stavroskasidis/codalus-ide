#!/usr/bin/env bash
# Builds the release packages for this machine's OS and architecture (M31, ADR 0028):
#   Windows: a Velopack Setup.exe (per user, no administrator rights) and the portable .zip, plus winget manifests
#   macOS:   a Velopack .pkg and a zip of Codalus IDE.app
#   Linux:   a Velopack AppImage, a .deb, an .rpm (when rpmbuild is available) and the .tar.gz
# and, for the self-updating installs (M32), the Velopack update feed and packages of the channel `<rid>-<kind>`.
#
# Usage: eng/package.sh [version] [kind]
#   version  what to stamp the build with (default: VERSION with -dev); see `codalus-release version`
#   kind     stable, nightly or dev: the update channel (default: dev, or nightly/stable from the version's form)
# Environment:
#   CODALUS_PREVIOUS_RELEASE  a folder with the previous release of this channel (its releases.<channel>.json and
#                              full .nupkg): Velopack then also builds a delta package
#   CODALUS_RELEASE_NOTES     a Markdown file with the release notes, shown by the update feed
#   CODALUS_FEED_KEY          the feed signing key (PEM; the FEED_SIGNING_KEY secret): signs releases.<channel>.json
#   CODALUS_COMPONENTS        a folder with the components job's components.jsonl (eng/package-components.sh): the
#                              parts every package names, built once (ADR 0119); required for a release in CI
#   CODALUS_PACKAGES_KEY      the package key (armored; the PACKAGES_GPG_PRIVATE_KEY secret): signs the .rpm, which
#                              the dnf repository serves from the release (eng/linux-repos.sh)
# Output: artifacts/packages/ (the Velopack feed and packages in artifacts/packages/velopack/), with SHA256SUMS-<rid>.txt;
#         CODALUS_PACKAGES_OUT names another folder (eng/test-update.sh builds into its own)
# Prerequisites: the .NET SDK (Native AOT toolchain), zip; vswhere on PATH on Windows; mksquashfs on Linux; rpmbuild
# for the .rpm.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/telemetry-optout.sh" # the tools' telemetry opt-outs (M59)

repo="$(cd "$(dirname "$0")/.." && pwd)"
base="$(tr -d '[:space:]' < "$repo/VERSION")"
version="${1:-$base-dev}"
case "$version" in
  *-nightly.*) default_kind=nightly ;;
  *-*) default_kind=dev ;;
  *) default_kind=stable ;;
esac
kind="${2:-$default_kind}"
rid="$(dotnet --info | awk '/RID:/ {print $2; exit}')"
channel="$rid-$kind"
out="${CODALUS_PACKAGES_OUT:-$repo/artifacts/packages}"
feed="$out/velopack"
stage="$repo/artifacts/package-stage/$rid"
app="$stage/codalus"
name="codalus-$version-$rid"
vpk_version="1.2.161" # the Velopack library's version in Directory.Packages.props

# Paths for the Windows tools (vpk, tar) from Git Bash.
native() { if command -v cygpath > /dev/null; then cygpath -w "$1"; else printf '%s' "$1"; fi; }
# sha256sum escapes a name with backslashes (a Windows path) by starting its line with one: only the hex digits count.
sha256() { (sha256sum "$1" 2> /dev/null || shasum -a 256 "$1") | cut -d' ' -f1 | tr -d '\\'; }

rm -rf "$stage" "$feed"
# This platform's earlier packages go, so versions never mix in the output (other platforms' stay, for CI artifacts).
rm -rf "$out"/codalus-*-"$rid".* "$out"/codalus-*-"$rid"-* "$out"/winget-* "$out/SHA256SUMS-$rid.txt"
mkdir -p "$app" "$out" "$feed"

# Native AOT links with the selected Xcode's clang and ld; use that Xcode's SDK too. Otherwise clang may pick a newer
# Command Line Tools SDK whose .tbd files that ld can't read ("tapi error: … unknown architecture").
if [ "$(uname -s)" = Darwin ] && [ -z "${SDKROOT:-}" ] && command -v xcrun > /dev/null; then
  SDKROOT="$(xcrun --sdk macosx --show-sdk-path 2> /dev/null || true)"
  [ -n "$SDKROOT" ] && export SDKROOT
fi
echo "== Publishing the shell ($rid, $version, channel $channel)"
dotnet publish "$repo/src/Codalus.Shell" -c Release -r "$rid" -o "$app" -p:Version="$version" -p:DebugType=none -p:DebugSymbols=false
# Symbols stay out of packages (they are large); CI keeps them as a separate artifact. On macOS, Native AOT writes the
# shell's as codalus.dSYM, a folder.
find "$app" -name '*.pdb' -delete
find "$app" -name '*.dSYM' -type d -prune -exec rm -rf {} +

echo "== Debugger (netcoredbg)"
if "$repo/eng/get-netcoredbg.sh" "$stage/netcoredbg"; then
  cp -R "$stage/netcoredbg" "$app/debugger"
else
  echo "netcoredbg is not available for $rid; the package has no debugger." >&2
fi
# The x64 debugger, for the programs of .NET 5 and earlier that run as x64 under Rosetta 2 (M33, ADR 0030).
if [ "$rid" = osx-arm64 ] && [ -d "$app/debugger" ] && "$repo/eng/get-netcoredbg.sh" --x64 "$stage/netcoredbg-x64"; then
  cp -R "$stage/netcoredbg-x64" "$app/debugger/x64"
fi

# The parts the package names instead of carrying them (issue #663, ADR 0119): release assets next to the packages,
# which the installed IDE downloads from the release of its own version on first use, checked against the SHA-256 in
# the package's components.json. The parts every package names (the portable hosts, the Linux servers, the Linux and
# Android debugger bundles) are built once, by the pipeline's components job: CODALUS_COMPONENTS names the folder of its
# components.jsonl. This package builds its own: the debugger for x64 programs on Apple silicon and the in-app debugger
# for iOS on macOS, the one for 32-bit .NET Framework programs on Windows. A release's builds only: a dev or update-test
# build has no release to download from, and names none (`-p:CodalusRemoteParts=true` publishes them into the app).
own=()
case "$rid" in
  osx-arm64) own=(debugger-osx-x64 debugger-ios-arm64) ;;
  win-x64) own=(debugger-win-x86) ;;
esac
rm -f "$out"/codalus-debugger-*.tar.gz "$out/components.jsonl"
if [ "$kind" = stable ] || [ "$kind" = nightly ]; then
  if [ ${#own[@]} -gt 0 ]; then
    echo "== This package's components: ${own[*]}"
    bash "$repo/eng/package-components.sh" "$version" "$out" "${own[@]}"
  fi
  if [ -n "${CODALUS_COMPONENTS:-}" ]; then
    [ -s "$CODALUS_COMPONENTS/components.jsonl" ] || { echo "CODALUS_COMPONENTS ($CODALUS_COMPONENTS) has no components.jsonl" >&2; exit 1; }
    cat "$CODALUS_COMPONENTS/components.jsonl" >> "$out/components.jsonl"
  elif [ "${GITHUB_ACTIONS:-}" = true ]; then
    echo "CODALUS_COMPONENTS isn't set: a release's packages must name the components job's parts" >&2
    exit 1
  else
    echo "warning: CODALUS_COMPONENTS isn't set: the package names none of the shared components (eng/package-components.sh)" >&2
  fi
  if [ -s "$out/components.jsonl" ]; then
    { echo '['; sed -e '$!s/$/,/' "$out/components.jsonl"; echo ']'; } > "$app/components.json"
    echo "== components.json:"
    cat "$app/components.json"
  fi
  rm -f "$out/components.jsonl"
fi

cp "$repo/LICENSE" "$repo/THIRD-PARTY-NOTICES.md" "$repo/README.md" "$app/"

# Velopack's packaging tool, pinned to the library's version (a mismatch is reported by vpk).
vpk_dir="$repo/.work/vpk-$vpk_version"
if [ ! -x "$vpk_dir/vpk" ] && [ ! -f "$vpk_dir/vpk.exe" ]; then
  dotnet tool install vpk --version "$vpk_version" --tool-path "$vpk_dir" > /dev/null
fi
vpk="$vpk_dir/vpk"
# vpk is a .NET 10 tool without a roll-forward policy: it runs on the .NET 11 of global.json's SDK (M30b), the only
# runtime that packaging jobs install.
export DOTNET_ROLL_FORWARD=Major
if [ -n "${CODALUS_PREVIOUS_RELEASE:-}" ] && [ -d "$CODALUS_PREVIOUS_RELEASE" ]; then
  echo "== Previous release of $channel (for a delta package)"
  cp "$CODALUS_PREVIOUS_RELEASE"/* "$feed/" 2> /dev/null || true
fi
# Delta packages need zstd on macOS and Linux (vpk brings its own on Windows): without it, full packages only.
delta=BestSpeed
if [[ "$rid" != win-* ]] && ! command -v zstd > /dev/null; then
  echo "warning: no zstd on the PATH: no delta package (sudo apt install zstd, brew install zstd)" >&2
  delta=None
fi
# The update test's builds (kind test) are an app of their own: they never share Velopack's caches, install folder or
# receipts with a real install on the same machine.
packid=Codalus
[ "$kind" != test ] || packid=CodalusUpdateTest
vpk_args=(--packId "$packid" --packVersion "$version" --packTitle "Codalus IDE" --packAuthors "Codalus IDE contributors"
  --runtime "$rid" --channel "$channel" --outputDir "$(native "$feed")" --delta "$delta")
if [ -n "${CODALUS_RELEASE_NOTES:-}" ] && [ -f "$CODALUS_RELEASE_NOTES" ]; then
  vpk_args+=(--releaseNotes "$(native "$CODALUS_RELEASE_NOTES")")
fi

case "$rid" in
  win-*)
    echo "== Windows: zip"
    rm -f "$out/$name.zip"
    # Windows PowerShell's Compress-Archive writes backslash separators; zip or Windows' bsdtar write portable archives.
    if command -v zip > /dev/null; then
      (cd "$stage" && zip -qr "$out/$name.zip" codalus)
    else
      (cd "$stage" && "${SYSTEMROOT:-C:/Windows}/System32/tar.exe" -a -cf "$(native "$out/$name.zip")" codalus)
    fi

    echo "== Windows: Setup.exe (Velopack)"
    "$vpk" pack "${vpk_args[@]}" --packDir "$(native "$app")" --mainExe codalus.exe --icon "$(native "$repo/assets/logo/codalus.ico")" \
      --shortcuts StartMenuRoot --skipVeloAppCheck # a Native AOT exe has no IL for vpk to look for VelopackApp.Run in
    mv "$feed/$packid-$channel-Setup.exe" "$out/$name-setup.exe"
    rm -f "$feed/$packid-$channel-Portable.zip" # the plain zip above is the portable build

    sha="$(sha256 "$out/$name-setup.exe")"
    manifests="$out/winget-$version"
    mkdir -p "$manifests"
    for template in "$repo/eng/packaging/winget/"*.yaml; do
      sed -e "s/{{VERSION}}/$version/g" -e "s/{{SHA256}}/$sha/g" -e "s/{{FILE}}/$name-setup.exe/g" "$template" > "$manifests/$(basename "$template")"
    done
    ;;
  osx-*)
    echo "== macOS: .pkg and .app (Velopack)"
    # Velopack puts the app in Contents/MacOS, where codesign takes a folder with a dot in its name for a nested bundle
    # and refuses to sign the app ("bundle format unrecognized"). Coverlet's Windows-only assemblies (runtimes/win/lib/
    # net8.0) are never loaded on macOS; anything else dotted is a layout to fix where it's made.
    find "$app/plugins" -path '*/coverage/*/runtimes/win' -type d -prune -exec rm -rf {} +
    dotted="$(cd "$app" && find . -mindepth 1 -type d -name '*.*')"
    if [ -n "$dotted" ]; then
      echo "These folders have a dot in their names, which macOS signing takes for bundles:" >&2
      echo "$dotted" >&2
      exit 1
    fi
    iconset="$stage/codalus.iconset"
    mkdir -p "$iconset"
    for size in 16 32 128 256 512; do
      cp "$repo/assets/logo/png/codalus-$size.png" "$iconset/icon_${size}x${size}.png"
    done
    cp "$repo/assets/logo/png/codalus-1024.png" "$iconset/icon_512x512@2x.png"
    iconutil -c icns "$iconset" -o "$stage/codalus.icns"
    # Bundle versions are numeric on macOS: the nightly part stays in the app's own version (`codalus --version`).
    sed -e "s/{{BUNDLE_VERSION}}/${version%%-*}/g" "$repo/eng/packaging/macos/Info.plist" > "$stage/Info.plist"
    sign_args=()
    keychain_args=()
    if [ -n "${CODALUS_CODESIGN_IDENTITY:-}" ]; then
      # D19: a Developer ID signs and Apple notarizes the app; the installer is signed and notarized below, once its
      # postinstall is ours. vpk signs the bundle deeply, so one entitlements file covers the shell, the hosts and
      # netcoredbg (Codalus.entitlements): vpk's default, from the .NET notarization guide (the hosts' runtime JITs
      # and is the user's .NET install, signed by Microsoft; plugins and packages bring native libraries signed by
      # anyone), plus com.apple.security.cs.debugger, since netcoredbg and the debug host read their debuggee's memory.
      # The plist has no comments: the kernel parses it too.
      sign_args=(--signAppIdentity "$CODALUS_CODESIGN_IDENTITY" --signEntitlements "$repo/eng/packaging/macos/Codalus.entitlements")
      if [ -n "${CODALUS_KEYCHAIN:-}" ]; then
        sign_args+=(--keychain "$CODALUS_KEYCHAIN")
        keychain_args=(--keychain "$CODALUS_KEYCHAIN")
      fi
      if [ -n "${CODALUS_NOTARY_PROFILE:-}" ]; then
        sign_args+=(--notaryProfile "$CODALUS_NOTARY_PROFILE")
      else
        echo "CODALUS_NOTARY_PROFILE isn't set: the app and the installer are signed but not notarized, and Gatekeeper refuses them." >&2
      fi
    fi
    "$vpk" pack "${vpk_args[@]}" --packDir "$app" --mainExe codalus --icon "$stage/codalus.icns" --plist "$stage/Info.plist" \
      ${sign_args[@]+"${sign_args[@]}"} # macOS bash 3.2 calls an empty array unbound under set -u
    # The app belongs to the user who installs it, so its updates need no administrator's password.
    bash "$repo/eng/packaging/macos/user-owned-pkg.sh" "$feed/$packid-$channel-Setup.pkg" "$out/$name.pkg" "Codalus IDE.app"
    rm "$feed/$packid-$channel-Setup.pkg"
    if [ -n "${CODALUS_CODESIGN_IDENTITY:-}" ]; then
      # A .pkg takes a Developer ID Installer certificate: the app's Developer ID Application one can't sign it.
      productsign --sign "${CODALUS_INSTALLER_IDENTITY:-$CODALUS_CODESIGN_IDENTITY}" ${keychain_args[@]+"${keychain_args[@]}"} \
        "$out/$name.pkg" "$stage/signed.pkg"
      mv "$stage/signed.pkg" "$out/$name.pkg"
      if [ -n "${CODALUS_NOTARY_PROFILE:-}" ]; then
        xcrun notarytool submit "$out/$name.pkg" --keychain-profile "$CODALUS_NOTARY_PROFILE" \
          ${keychain_args[@]+"${keychain_args[@]}"} --wait
        xcrun stapler staple "$out/$name.pkg"
        # What a downloaded copy meets: Gatekeeper's verdict on the installer and on the app the portable zip holds.
        spctl --assess --type install -vv "$out/$name.pkg"
      fi
    fi
    mv "$feed/$packid-$channel-Portable.zip" "$out/$name.app.zip"
    ;;
  linux-*)
    echo "== Linux: tar.gz"
    tar -C "$stage" -czf "$out/$name.tar.gz" codalus
    arch="${rid#linux-}"
    [ "$arch" = "x64" ] && debarch=amd64 || debarch="$arch"
    [ "$arch" = "x64" ] && rpmarch=x86_64 || rpmarch=aarch64
    # A prerelease sorts before its release in both formats: 0.2.0~nightly.20261011.1 < 0.2.0.
    pkgversion="${version//-/\~}"
    if command -v dpkg-deb > /dev/null; then
      echo "== Linux: deb"
      deb="$stage/deb"
      mkdir -p "$deb/DEBIAN" "$deb/opt" "$deb/usr/bin" "$deb/usr/share/applications" "$deb/usr/share/icons/hicolor/256x256/apps"
      cp -R "$app" "$deb/opt/codalus"
      ln -s /opt/codalus/codalus "$deb/usr/bin/codalus"
      cp "$repo/eng/packaging/linux/codalus.desktop" "$deb/usr/share/applications/"
      cp "$repo/assets/logo/png/codalus-256.png" "$deb/usr/share/icons/hicolor/256x256/apps/codalus.png"
      sed -e "s/{{VERSION}}/$pkgversion/g" -e "s/{{ARCH}}/$debarch/g" "$repo/eng/packaging/linux/control" > "$deb/DEBIAN/control"
      dpkg-deb --root-owner-group --build "$deb" "$out/$name.deb"
    fi
    if command -v rpmbuild > /dev/null; then
      echo "== Linux: rpm"
      rpmtop="$stage/rpm"
      mkdir -p "$rpmtop/SPECS" "$rpmtop/RPMS"
      sed -e "s|{{VERSION}}|$pkgversion|g" -e "s|{{STAGE}}|$app|g" -e "s|{{REPO}}|$repo|g" \
        "$repo/eng/packaging/linux/codalus.spec" > "$rpmtop/SPECS/codalus.spec"
      # rpm's v4 package format, signed with a v4 signature (below). rpm 6 (Ubuntu 26.04's runners) builds v6 by default and
      # signs it with a v6 signature only, which rpm 4 (Fedora 42, RHEL 9 and 10) ignores: dnf refused the 0.13.0 release's
      # package as "not signed" (run 43663228796). rpm 4 doesn't know the macro and builds v4 anyway.
      rpmbuild --quiet -bb --target "$rpmarch" --define "_topdir $rpmtop" --define "_rpmformat 4" "$rpmtop/SPECS/codalus.spec"
      mv "$rpmtop/RPMS/$rpmarch/"codalus-*.rpm "$out/$name.rpm"
      # The dnf repository serves this very file from the release (eng/linux-repos.sh), with gpgcheck on.
      if [ -n "${CODALUS_PACKAGES_KEY:-}" ]; then
        echo "== Linux: sign the rpm"
        gnupg="$(mktemp -d)"
        printf '%s\n' "$CODALUS_PACKAGES_KEY" | GNUPGHOME="$gnupg" gpg --batch --quiet --import
        fingerprint="$(GNUPGHOME="$gnupg" gpg --list-secret-keys --with-colons | awk -F: '/^fpr/ {print $10; exit}')"
        # rpm's default gpg is gpg2, which Debian and Ubuntu don't have.
        rpmsign --addsign --define "_gpg_name $fingerprint" --define "_gpg_path $gnupg" --define "__gpg $(command -v gpg)" \
          --define "_gpg_sign_cmd_extra_args --batch --pinentry-mode loopback --passphrase ''" "$out/$name.rpm" > /dev/null
        GNUPGHOME="$gnupg" gpgconf --kill gpg-agent 2> /dev/null || true
        rm -rf "$gnupg"
      fi
    else
      echo "No rpmbuild on this machine: no .rpm." >&2
    fi

    echo "== Linux: AppImage (Velopack)"
    "$vpk" pack "${vpk_args[@]}" --packDir "$app" --mainExe codalus --icon "$repo/assets/logo/png/codalus-512.png" \
      --categories "Development;IDE"
    mv "$feed/$packid-$channel.AppImage" "$out/$name.AppImage"
    ;;
esac

# The previous release's files were inputs only: the feed keeps its entries, and their packages stay in their release.
if [ -n "${CODALUS_PREVIOUS_RELEASE:-}" ] && [ -d "$CODALUS_PREVIOUS_RELEASE" ]; then
  for previous in "$CODALUS_PREVIOUS_RELEASE"/*.nupkg; do
    [ -e "$previous" ] && rm -f "$feed/$(basename "$previous")"
  done
fi

# The .NET runtime this release's hosts need (M49, ADR 0080), in the feed before it's signed: an installed IDE compares it
# with the runtimes it finds before it downloads the release, so an update can't leave it unable to start its hosts.
echo "== The hosts' .NET runtime in the update feed"
for file in "$feed"/releases.*.json; do
  [ -e "$file" ] || continue
  dotnet run --project "$repo/eng/Codalus.Release" -- feed-runtime "$(native "$file")" "$version" "$(native "$app")"
done

# The feed signature (M32, ADR 0029): base64 of an ECDSA P-256 / SHA-256 signature over the feed's bytes, which the app
# checks with the project's public key (eng/packaging/update-feed-key.pub.pem) before it trusts the feed's hashes.
if [ -n "${CODALUS_FEED_KEY:-}" ]; then
  echo "== Signing the update feed"
  key_file="$(mktemp)"
  trap 'rm -f "$key_file"' EXIT
  printf '%s\n' "$CODALUS_FEED_KEY" > "$key_file"
  for file in "$feed"/releases.*.json; do
    openssl dgst -sha256 -sign "$key_file" "$file" | openssl base64 -A > "$file.sig"
  done
  rm -f "$key_file"
else
  echo "CODALUS_FEED_KEY isn't set: the update feed is unsigned, and installed builds will refuse it." >&2
fi

echo "== Checksums"
(cd "$out" && for file in "$name".* "$name"-* codalus-debugger-"$version"-*.tar.gz velopack/*; do
  [ -f "$file" ] && printf '%s  %s\n' "$(sha256 "$file")" "$(basename "$file")"
done) > "$out/SHA256SUMS-$rid.txt"

echo "== Packages in $out:"
ls -la "$out" "$feed"
