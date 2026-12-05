#!/usr/bin/env bash
# Builds the parts that packages name instead of carrying them (issue #663, ADR 0119), as release assets: each a
# .tar.gz with one top folder, which the installed IDE downloads from the release of its own version the first time a
# feature needs it, checks against the SHA-256 its package lists, and unpacks into its cache (ComponentDownloads).
#
# Usage: eng/package-components.sh <version> <output folder> <component>...
# Components:
#   remote-hosts           the build, C#, markup and plugin hosts, portable (IL, no ReadyToRun): a remote window copies
#                          them to a machine of another platform than this one          codalus-hosts-<v>-portable.tar.gz
#   server-<rid>           the remote server, self-contained and trimmed (linux-x64, linux-arm64)
#                                                                                       codalus-server-<v>-<rid>.tar.gz
#   debugger-<rid>         the Codalus debugger's bundle: codalus-debughost with its own runtime, for a remote Linux
#                          target (linux-x64, linux-arm64), Android (android-x64, android-arm64: linux-bionic on
#                          Android's runtime), x64 programs on Apple silicon (osx-x64) or 32-bit .NET Framework
#                          programs (win-x86); for ios-arm64, the in-app debugger (CodalusDebugger.framework, macOS
#                          only)                                                         codalus-debugger-<v>-<rid>.tar.gz
# Writes the assets into <output folder>, and one line per asset to <output folder>/components.jsonl: its id, asset,
# SHA-256, size and download URL (the release v<version> of GITHUB_REPOSITORY), which eng/package.sh puts into the
# package's components.json. Every part builds on any OS but ios-arm64.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/telemetry-optout.sh" # the tools' telemetry opt-outs (M59)

version="${1:?usage: eng/package-components.sh <version> <output folder> <component>...}"
out="${2:?usage: eng/package-components.sh <version> <output folder> <component>...}"
shift 2
repo="$(cd "$(dirname "$0")/.." && pwd)"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
stage="$repo/artifacts/components-stage"
sha256() { (sha256sum "$1" 2> /dev/null || shasum -a 256 "$1") | cut -d' ' -f1 | tr -d '\\'; }
# A build's id: the version and the start of the main file's SHA-256, as the shell's publish names a bundle's build
# (a remote target keeps one copy of the debugger per id).
build_id() { printf '%s-%s\n' "$version" "$(sha256 "$1" | cut -c1-12)"; }

# <id> <asset> <stage folder holding the one top folder>: packs it and adds its line to the index.
pack() {
  local id="$1" asset="$2" from="$3"
  # Relative paths: Git Bash's tar and Windows' own both take them.
  (cd "$from" && tar -czf "$out/$asset" "$(ls -A)")
  local size url
  size="$(wc -c < "$out/$asset" | tr -d '[:space:]')"
  url="https://github.com/${GITHUB_REPOSITORY:-codalus-dev/codalus-ide}/releases/download/v$version/$asset"
  printf '{"id":"%s","asset":"%s","sha256":"%s","size":%s,"url":"%s"}\n' "$id" "$asset" "$(sha256 "$out/$asset")" "$size" "$url" >> "$out/components.jsonl"
  echo "$asset"
}

for component in "$@"; do
  work="$stage/$component"
  rm -rf "$work"
  mkdir -p "$work/top"
  # Each publish has its own obj and bin (--artifacts-path): the shell's publish of the same projects isn't touched.
  case "$component" in
    remote-hosts)
      for host in Projects.Host:buildhost LanguageServices.Host:lshost Markup.Host:markuphost Plugins.Host:pluginhost; do
        dotnet publish "$repo/src/Codalus.${host%%:*}" -c Release --no-self-contained -p:UseAppHost=false -p:PublishReadyToRun=false \
          -p:Version="$version" -p:DebugType=none --artifacts-path "$work/build" -o "$work/top/hosts/${host##*:}" -nologo -v quiet >&2
        # No remote machine is Windows, and macOS packaging refuses a folder with a dot in its name (as the shell's publish).
        rm -rf "$work/top/hosts/${host##*:}/runtimes/win"
      done
      pack "$component" "codalus-hosts-$version-portable.tar.gz" "$work/top"
      ;;
    server-linux-x64 | server-linux-arm64)
      rid="${component#server-}"
      dotnet publish "$repo/src/Codalus.Remote.Server" -c Release -r "$rid" --self-contained -p:PublishSingleFile=true -p:PublishTrimmed=true \
        -p:Version="$version" -p:DebugType=none --artifacts-path "$work/build" -o "$work/top/codalus-server" -nologo -v quiet >&2
      pack "$component" "codalus-server-$version-$rid.tar.gz" "$work/top"
      ;;
    debugger-ios-arm64)
      dotnet publish "$repo/src/Codalus.Debugging.Device" -c Release -p:Version="$version" --artifacts-path "$work/build" \
        -o "$work/top/codalus-debugger" -nologo -v quiet >&2
      build_id "$work/top/codalus-debugger/CodalusDebugger.framework/CodalusDebugger" > "$work/top/codalus-debugger/bundle.id"
      pack "$component" "codalus-debugger-$version-ios-arm64.tar.gz" "$work/top"
      ;;
    debugger-*)
      rid="${component#debugger-}"
      publish_rid="$rid"
      case "$rid" in android-*) publish_rid="linux-bionic-${rid#android-}" ;; esac
      dotnet publish "$repo/src/Codalus.Debugging.Host" -c Release -r "$publish_rid" -p:CodalusDebuggerBundle=true -p:Version="$version" \
        --artifacts-path "$work/build" -o "$work/top/codalus-debugger" -nologo -v quiet >&2
      find "$work/top" -name '*.pdb' -delete
      build_id "$work/top/codalus-debugger/codalus-debughost.dll" > "$work/top/codalus-debugger/bundle.id"
      pack "$component" "codalus-debugger-$version-$rid.tar.gz" "$work/top"
      ;;
    *)
      echo "eng/package-components.sh: unknown component $component" >&2
      exit 2
      ;;
  esac
  rm -rf "$work"
done
