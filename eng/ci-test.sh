#!/usr/bin/env bash
# Runs one shard of the tests (CI runs the shards on separate runners at the same time, and macOS all five in one job;
# pipeline.yml):
#   shell-1  the Shell tests but the classes listed in eng/ci-shell-second-half.txt and eng/ci-shell-third.txt
#   shell-2  the classes of eng/ci-shell-second-half.txt
#   shell-3  the classes of eng/ci-shell-third.txt
#   others   every other test project (CI runs debug-netcoredbg after it, in the same job)
#   debug-netcoredbg  the debugger classes in eng/ci-debug-parity.txt again under netcoredbg, the fallback (M58, ADR
#                     0094: every other shard runs them under the default, Codalus IDE's own CoreCLR adapter)
#   debug-codalus     those classes under the Codalus debugger, for a runner that runs no other shard (Linux arm64)
#   projects          the test projects given after the configuration, which it builds itself, and the classes that
#                     scan every tracked file (eng/ci-repo-scan.txt): a pull request that changes only the areas of
#                     eng/ci-isolated-paths.txt (eng/ci-scope.sh)
# Usage: eng/ci-test.sh <shard> [Release|Debug] [test project...]
# Bash 3.2 (macOS): no mapfile, and an empty array is expanded with ${array[@]+"${array[@]}"} under set -u.
set -euo pipefail
. "$(dirname "${BASH_SOURCE[0]}")/telemetry-optout.sh" # the tools' telemetry opt-outs (M59)
shard="${1:?shard: shell-1, shell-2, shell-3, others, debug-netcoredbg, debug-codalus or projects}"
configuration="${2:-Release}"
cd "$(dirname "$0")/.."

# A hang is reported twice, well inside the job's 50 minutes (pipeline.yml), instead of the job timing out without a
# word: after 10 minutes in one test, the test watchdog (tests/Shared/TestWatchdog.cs) names it and prints the managed
# stacks of the test process and its hosts (dotnet-stack); after 15 minutes without a test finishing, HangDump names
# the tests still running, dumps the process tree into the results folder (which CI uploads) and ends it, so the job
# fails instead of being cancelled. HangDump before 2.1 printed nothing: it turned itself off under dotnet test.
export CODALUS_TEST_WATCHDOG_MINUTES="${CODALUS_TEST_WATCHDOG_MINUTES:-10}"
results="$PWD/artifacts/test-results/$shard"
# The tests running now, as the watchdog sees them every 15 s (running-<pid>.txt), which the live output sends off the
# runner: a runner lost in macOS shell-2 left the tests that had ended, not the ones running (dry run 44944708088).
export CODALUS_TEST_RUNNING_DIR="$results"
# On the macOS runner the Shell shards' hang ends the tests without a dump: twice the runner was lost 46 minutes into
# shell-2 (runs 40255384457 and 40453091722, and the job's timeout in 40241261003), where a hang's 15 minutes after the
# shard's usual 30 put HangDump dumping the Shell tests' tree (the test process, its hosts and their build nodes) on a
# 7 GB runner; a lost runner keeps neither its log nor its artifacts, so nothing said which test. The watchdog's stacks
# (dotnet-stack, at 10 minutes) are in the log instead, and HangDump still names the tests still running and ends them.
# The runner was lost a third time without the dump (run 40675641432), so the dump wasn't the cause: pipeline.yml now
# stops macOS shell-2's step at 40 minutes, which keeps the log and the results folder.
dump=Mini
[[ "${RUNNER_OS:-}" == "macOS" && "$shard" == shell-* ]] && dump=None
hang=(--hangdump --hangdump-timeout 15m --hangdump-type "$dump" --results-directory "$results")
common=(-c "$configuration" --no-build -- "${hang[@]}")
mkdir -p "$results"
# netcoredbg's DAP log of every debug session (--engineLogging, a few KB each), in the results folder that CI uploads
# when the shard fails: a func-eval netcoredbg refused once on Windows (0x80131313, CORDBG_E_FUNC_EVAL_BAD_START_POINT,
# which the runtime returns while an aborted func-eval is pending; netcoredbg aborts one after 5 s) left no trace of
# the evaluation before it (DataTipDebuggerTests, run 40375629247).
export CODALUS_NETCOREDBG_LOG="${CODALUS_NETCOREDBG_LOG:-$results/netcoredbg}"
# And Codalus IDE's CoreCLR adapter's log of every session, in every shard: ClrDebuggerTests runs in others too, where
# a func-eval that timed out (ToUpper, Windows, run 41459412070) left no log, so not the thread stacks the adapter
# writes at a func-eval's timeout.
export CODALUS_CLR_DEBUGGER_LOG="${CODALUS_CLR_DEBUGGER_LOG:-$results/clr-dap}"
# vscode-js-debug's log of every browser debugging session, there too: on Windows js-debug twice failed to launch
# Chrome with "Could not attach to main target" and nothing else (CompoundDebugTests, PR #279's run 41502391209).
export CODALUS_JSDEBUG_TRACE="${CODALUS_JSDEBUG_TRACE:-$results/js-debug}"

# Why an MSBuild worker node dies mid-build. The build host's builds failed now and then on the macOS runner with
# "MSB4166: Child node "2" exited prematurely" and nothing else (DotNetTestRunControlTests, BuildIntegrationTests;
# runs 39172828497 and 39782528364), which is what a node killed with SIGKILL prints: a node that crashes in managed
# code writes MSBuild_*.failure.txt, by default to a temp folder the runner throws away, so it goes to the results
# folder (uploaded when the job fails). A node killed by the kernel for memory (the macOS runner has 7 GB, and runs
# every test module at once) or one that crashed natively leaves no trace there, so on CI this also samples the free
# memory while the tests run and, at the end, prints the kernel's memory kills and the crash reports of the run.
msbuild_debug="$results/msbuild"
mkdir -p "$msbuild_debug"
MSBUILDDEBUGPATH="$msbuild_debug"
command -v cygpath > /dev/null && MSBUILDDEBUGPATH="$(cygpath -w "$msbuild_debug")" # Git Bash: MSBuild wants a Windows path
export MSBUILDDEBUGPATH
# The fixtures' own builds (a test's `dotnet build` of its sample) start MSBuild nodes of their own, which end with the
# build: by default the CLI leaves its nodes running for the next build to reuse, so the test modules that build at once
# shared one set of long-lived nodes, connected and handed over between processes. Three times on the macOS runner a
# fixture's build failed with MSB4166 in such a node, twice reading its pipe ("No buffer space available", ENOBUFS)
# and once in its shutdown ("MSB0001: Entry must be waiting on another request to be unblocked"), runs 40375629247,
# 40869489322 and 40918787207 (docs/ci-flakes.md). The IDE's own builds never reuse nodes (SolutionBuilder).
export MSBUILDDISABLENODEREUSE=1
started_at="$(date '+%Y-%m-%d %H:%M:%S')"
touch "$results/.started"
# Each sample also goes to the log as one line (the free memory, the swap in use, the number of processes and the
# largest three), so it shows as the shard runs: a runner that is lost (macOS shell-2, runs 40241261003 and 40255384457,
# M51) uploads neither the results folder nor its log, and only the live log was there to read.
sampler=
if [[ "${CI:-}" == "true" && "$(uname)" == "Darwin" ]]; then
  (
    while :; do
      {
        now="$(date -u +%H:%M:%S)"
        free="$(sysctl -n kern.memorystatus_level)"
        swap="$(sysctl -n vm.swapusage)"
        # The load average, from the kernel's counters: not ps's %cpu, which reads each process's task information
        # and blocks while ReportCrash holds a crashed one (TestWatchdog). A runner lost with 62% of its memory free
        # left nothing on its CPU (dry run 44944708088).
        load="$(sysctl -n vm.loadavg | tr -d '{}' | awk '{ print $1, $2, $3 }')"
        top="$(ps -axo rss=,pid=,ppid=,args= | sort -nr)"
        # A runner lost with its load rising from 39 to 79 in its last minute, on three cores, its memory 70% free
        # (stress run 44992968217, shell-2) couldn't say whether the tests started that many threads or the VM was
        # starved: so each sample counts the processes (by program, from the same ps) and top's threads and CPU split.
        # top reads every task as %cpu does, so it gets 6 seconds and is ended after that ("top: no answer").
        counts="$(echo "$top" | awk '{ n = $4; for (i = 5; i <= NF; i++) if ($i ~ /\.dll$/) { n = $i; break }; sub(".*/", "", n); c[n]++ } END { for (n in c) print c[n], n }' | sort -nr | head -5 | tr '\n' ' ')"
        # A runner lost with its CPU busy, not starved (0% idle, 67 to 82% user, the load 22 to 29 on three cores, its
        # memory 73% free; PR #530's run 45328698794, shell-1) couldn't say what kept it busy: the processes below are
        # the largest, not the busiest. So top also lists its five busiest processes by CPU, with their threads, from
        # its second sample (the first one's %CPU is since the process started).
        top -l 2 -n 5 -o cpu -stats pid,cpu,th,command -s 1 > "$results/.top" 2>/dev/null &
        topper=$!
        for _ in 1 2 3 4 5 6; do kill -0 "$topper" 2>/dev/null || break; sleep 1; done
        busiest=
        kill -KILL "$topper" 2>/dev/null && cpu="top: no answer" \
          || { cpu="$(awk '/^Processes:/ { p = $0 } /^CPU usage:/ { c = $0 } END { print p "; " c }' "$results/.top" | tr -s ' ')"
               busiest="$(awk '/^PID/ { n++; next } n == 2 && NF >= 4 && k < 5 { c = $4; for (i = 5; i <= NF; i++) c = c " " $i; printf "%s%s %s %s%% th=%s", (k++ ? ", " : ""), c, $1, $2, $3 }' "$results/.top")"; }
        echo "$now free=$free% swap: $swap load: $load processes=$(echo "$top" | wc -l | tr -d ' ')" >> "$results/memory.txt"
        echo "  $cpu; most: $counts" >> "$results/memory.txt"
        [[ -n "$busiest" ]] && echo "  busiest: $busiest" >> "$results/memory.txt"
        echo "$top" | head -6 | cut -c1-200 >> "$results/memory.txt"
        used="$(echo "$swap" | awk '{ for (i = 1; i < NF; i++) if ($i == "used") print $(i + 2) }')"
        largest="$(echo "$top" | head -3 | awk '{ n = $4; for (i = 5; i <= NF; i++) if ($i ~ /\.dll$/) { n = $i; break }; sub(".*/", "", n); printf " %dM %s", $1 / 1024, n }')"
        echo "[memory] $now free=$free% swap=$used load=${load// /,} processes=$(echo "$top" | wc -l | tr -d ' ') largest:$largest"
      } 2>/dev/null || true
      sleep 15
    done
  ) &
  sampler=$!
elif [[ "${CI:-}" == "true" && "$(uname)" == "Linux" ]]; then
  # The same on Linux: an ubuntu-latest runner went silent in shell-2 with nothing left of the job (PR #337's run
  # 43293835263), and Linux had no memory samples at all. The live-output action sends memory.txt off the runner as it
  # grows (.github/actions/live-output).
  (
    set +eo pipefail
    while :; do
      {
        now="$(date -u +%H:%M:%S)"
        memory="$(awk '/^MemTotal:/ { t = $2 } /^MemAvailable:/ { a = $2 } /^SwapTotal:/ { st = $2 } /^SwapFree:/ { sf = $2 }
          END { printf "free=%d%% available=%dM swap=%dM", a * 100 / t, a / 1024, (st - sf) / 1024 }' /proc/meminfo)"
        top="$(ps -eo rss=,pid=,ppid=,args= --sort=-rss | head -6)"
        # With the load and the processes and threads, as on macOS (stress run 44992968217).
        load="$(cut -d' ' -f1-4 /proc/loadavg)"
        echo "$now $memory load: $load processes=$(ps -e --no-headers | wc -l | tr -d ' ') threads=$(ps -eL --no-headers | wc -l | tr -d ' ')" >> "$results/memory.txt"
        echo "$top" | cut -c1-200 >> "$results/memory.txt"
        largest="$(echo "$top" | head -3 | awk '{ n = $4; for (i = 5; i <= NF; i++) if ($i ~ /\.dll$/) { n = $i; break }; sub(".*/", "", n); printf " %dM %s", $1 / 1024, n }')"
        echo "[memory] $now $memory processes=$(ps -e --no-headers | wc -l | tr -d ' ') largest:$largest"
      } 2>/dev/null || true
      # A second at a time, as on Windows below: the report ends this loop with kill.
      for _ in {1..15}; do sleep 1; done
    done
  ) &
  sampler=$!
elif [[ "${CI:-}" == "true" && "${RUNNER_OS:-}" == "Windows" ]]; then
  # How busy the runner is: three processes stalled for minutes at once in Windows others (a design-time build of one
  # project took 54 s, the language host never reported, the desktop CLR never stopped at its breakpoint; PR #296's run
  # 41685545193), and nothing said whether the machine was starved or by what. Each sample: the CPU in use, the free
  # memory, the threads waiting for a CPU and for the disk, and the busiest processes (percent of one core), in the log
  # ([load]) and in load.txt in the results.
  (
    set +eo pipefail
    while :; do
      {
        now="$(date -u +%H:%M:%S)"
        load="$(typeperf '\Processor(_Total)\% Processor Time' '\Memory\Available MBytes' '\System\Processor Queue Length' \
          '\PhysicalDisk(_Total)\Current Disk Queue Length' -sc 1 2> /dev/null | tr -d '\r' | awk -F'","' '/^"[0-9]/ { sub(/"$/, ""); printf "cpu=%d%% free=%dM cpu-queue=%d disk-queue=%d", $2, $3, $4, $5 }')"
        processes="$(typeperf '\Process(*)\% Processor Time' -sc 1 2> /dev/null | tr -d '\r')"
        busiest="$(awk -F'","' '
          /PDH-CSV/ { for (i = 2; i <= NF; i++) { n = $i; sub(/.*Process\(/, "", n); sub(/\).*/, "", n); name[i] = n } }
          /^"[0-9]/ { for (i = 2; i <= NF; i++) { v = $i; gsub(/"/, "", v); if (name[i] !~ /^(_Total|Idle|)$/ && v + 0 >= 5) printf "%d %s\n", v, name[i] } }' <<< "$processes" | sort -nr | head -5 | awk '{ printf " %d%% %s", $1, $2 }')"
        # How many processes are alive, and the programs with the most of them: git failed to start with 0xC0000142
        # (STATUS_DLL_INIT_FAILED) in Windows shell-2 and the runner went silent two minutes later, with 12 GB free
        # (develop's dry run 46172021141). A desktop heap filled by processes or consoles left alive would do both.
        alive="$(awk -F'","' '
          /PDH-CSV/ { for (i = 2; i <= NF; i++) { n = $i; sub(/.*Process\(/, "", n); sub(/\).*/, "", n); sub(/#[0-9]+$/, "", n); if (n !~ /^(_Total|Idle|)$/) { count[n]++; total++ } }
                      printf "%d", total; for (n in count) if (count[n] >= 3) printf "\n%d %s", count[n], n }' <<< "$processes" | { read -r total; echo -n "processes=$total"; sort -nr | head -4 | awk '{ printf " %d %s", $1, $2 }'; })"
        echo "$now $load busiest:$busiest alive: $alive" >> "$results/load.txt"
        echo "[load] $now $load busiest:$busiest alive: $alive"
      } 2> /dev/null || true
      # A second at a time: the report ends this loop with kill, and a sleep it leaves behind holds the step's log open
      # until it ends (the report then waits 2 s).
      for _ in {1..15}; do sleep 1; done
    done
  ) &
  sampler=$!
fi

# The free disk, on the Linux and macOS runners. Ubuntu's others filled its runner's disk, and the runner died with "No
# space left on device", keeping neither its log nor its results (PR #268, run 41357428702): a runner with a 72 GB disk,
# 6 GB free once the solution was built (run 41365055187, which this guard caught; .github/actions/setup now makes room
# there). Below 20 GB free each sample says so with the largest folders; below 5 GB the test processes are ended, so
# the step fails naming them and the runner still uploads the log and the results.
guard=
if [[ "${CI:-}" == "true" && "${RUNNER_OS:-}" != "Windows" ]]; then
  (
    # Not the script's -e and pipefail: head ending the listing's pipe ended the guard.
    set +eo pipefail
    while :; do
      free="$(df -Pk "$PWD" 2>/dev/null | awk 'NR == 2 { print int($4 / 1048576) }')"
      if [[ -n "$free" ]] && (( free < 20 )); then
        # The tests are ended first: listing the folders takes a while, which a runaway writer doesn't wait for.
        (( free < 5 )) && pkill -KILL -f 'Codalus\.[A-Za-z.]*Tests' 2>/dev/null
        {
          echo "[disk] $(date -u +%H:%M:%S) ${free} GB free; the largest folders:"
          du -xk -d 3 "${TMPDIR:-/tmp}" /tmp "$HOME" "$PWD" 2>/dev/null | sort -nr | head -15 | awk '{ printf "  %d MB %s\n", $1 / 1024, $2 }'
        } | tee -a "$results/disk.txt"
        if (( free < 5 )); then
          echo "::error title=$shard on ${RUNNER_OS:-?}::The disk was almost full (${free} GB free): the tests were ended. The largest folders are in the log ([disk]) and in disk.txt."
          break
        fi
      fi
      sleep 5
    done
  ) &
  guard=$!
fi

# Every test command's output goes to console.txt, so the report can name the failed tests: as annotations on the run's
# page and in the job's summary, where a failure is read first (a job that stops the run shows as cancelled, and its log
# is thousands of lines). eng/ci-failures.sh reads them from there to tell a new failure from a known flake. A tail shows
# the file in the log as it grows. Not a pipe through tee: a process the tests leave running (a build server, an MSBuild
# node) inherits the pipe and holds it open, and tee waited for it after the tests had ended until the step timed out
# (Windows shell-1, run 40571698799: the tests took 14 minutes, the step 40). A file doesn't wait for anyone.
console="$results/console.txt"
: > "$console"
tail -n +1 -f "$console" &
tailer=$!

# What the report reads may be missing or fail: that never changes the shard's outcome.
report() {
  set +eo pipefail
  if [[ -n "$sampler" ]]; then
    pkill -P "$sampler" 2>/dev/null
    kill "$sampler" 2>/dev/null
  fi
  if [[ -n "$guard" ]]; then
    pkill -P "$guard" 2>/dev/null
    kill "$guard" 2>/dev/null
  fi
  sleep 2 # the tail reads the file about once a second: its last lines reach the log first
  kill "$tailer" 2>/dev/null
  local failed
  failed="$(awk '{ gsub(/\033\[[0-9;]*m/, ""); print }' "$console" 2>/dev/null | grep -E '^(failed [A-Za-z_]|\[[0-9:]+\] [A-Za-z_][A-Za-z0-9_.]+)' | sort -u | head -30)"
  if [[ -n "$failed" ]]; then
    echo "Failed tests (and tests still running at a hang):"
    echo "$failed"
    if [[ "${GITHUB_ACTIONS:-}" == "true" ]]; then
      echo "$failed" | while IFS= read -r line; do echo "::error title=$shard on ${RUNNER_OS:-?}::$line"; done
      [[ -n "${GITHUB_STEP_SUMMARY:-}" ]] && { echo "### Failed tests ($shard, ${RUNNER_OS:-?})"; echo; echo "$failed" | sed 's/^/- /'; echo; echo "Investigate before re-running: docs/ci-flakes.md."; } >> "$GITHUB_STEP_SUMMARY"
    fi
  fi
  local failures
  failures="$(find "$msbuild_debug" -name 'MSBuild_*.failure.txt' 2>/dev/null)"
  if [[ -n "$failures" ]]; then
    echo "MSBuild nodes that failed (MSBUILDDEBUGPATH):"
    echo "$failures" | while IFS= read -r file; do echo "== $file"; head -40 "$file"; done
  fi
  [[ "${CI:-}" == "true" ]] || return 0
  if [[ "$(uname)" == "Darwin" ]]; then
    local predicate='process == "kernel" AND (eventMessage CONTAINS[c] "memorystatus" OR eventMessage CONTAINS[c] "jetsam" OR eventMessage CONTAINS[c] "low swap" OR eventMessage CONTAINS[c] "exceeded mem limit")'
    { sudo -n log show --style compact --start "$started_at" --predicate "$predicate" 2>/dev/null \
      || log show --style compact --start "$started_at" --predicate "$predicate" 2>/dev/null; } | tail -n 3000 > "$results/kernel-memory.txt"
    echo "Processes the kernel killed for memory during the tests (all its memory lines: kernel-memory.txt in the results):"
    local kills
    kills="$(grep -i "kill" "$results/kernel-memory.txt")"
    if [[ -n "$kills" ]]; then echo "$kills" | head -50; else echo "  none"; fi
    if [[ -s "$results/memory.txt" ]]; then
      echo "Least free memory while the tests ran (every 15 seconds: memory.txt in the results):"
      awk '/ free=/ { v = $2; sub("free=", "", v); sub("%", "", v); print v " " $0 }' "$results/memory.txt" | sort -n | head -3 | cut -d' ' -f2-
    fi
    mkdir -p "$results/crash-reports"
    find "$HOME/Library/Logs/DiagnosticReports" /Library/Logs/DiagnosticReports -maxdepth 1 -type f -newer "$results/.started" \
      \( -name '*.ips' -o -name '*.crash' \) -exec cp {} "$results/crash-reports/" \; 2>/dev/null
    echo "Crash reports written during the tests (crash-reports in the results):"
    local any= crash
    for crash in "$results"/crash-reports/*; do
      [[ -f "$crash" ]] || continue
      any=1
      echo "== $(basename "$crash"): $(grep -o '"procPath" *: *"[^"]*"\|"signal" *: *"[^"]*"\|"indicator" *: *"[^"]*"' "$crash" | head -3 | tr '\n' ' ')"
    done
    [[ -n "$any" ]] || echo "  none"
  elif [[ "$(uname)" == "Linux" ]]; then
    echo "Processes the kernel killed for memory during the tests:"
    local oom
    oom="$(sudo -n dmesg 2>/dev/null | grep -i "out of memory\|killed process\|oom-kill" | tail -20)"
    if [[ -n "$oom" ]]; then echo "$oom"; else echo "  none"; fi
    if [[ -s "$results/memory.txt" ]]; then
      echo "Least free memory while the tests ran (every 15 seconds: memory.txt in the results):"
      awk '/ free=/ { v = $2; sub("free=", "", v); sub("%", "", v); print v " " $0 }' "$results/memory.txt" | sort -n | head -3 | cut -d' ' -f2-
    fi
  elif [[ -s "$results/load.txt" ]]; then
    echo "The busiest moments while the tests ran (most threads waiting for a CPU; every 15 seconds: load.txt in the results):"
    awk '{ v = $4; sub("cpu-queue=", "", v); print v " " $0 }' "$results/load.txt" | sort -nr | head -3 | cut -d' ' -f2-
  fi
}
trap report EXIT
# The classes of a list file, one per line (# starts a comment).
classes_of() {
  while IFS= read -r line; do
    line="${line%%#*}"
    line="$(echo "$line" | tr -d '[:space:]')"
    [[ -n "$line" ]] && echo "$line"
  done < "$1"
}

# A class in both lists would run twice and never in shell-1's place: the lists say which shard, once.
twice="$(sort <(classes_of eng/ci-shell-second-half.txt) <(classes_of eng/ci-shell-third.txt) | uniq -d)"
if [[ -n "$twice" ]]; then
  echo "::error::In both eng/ci-shell-second-half.txt and eng/ci-shell-third.txt: $twice" >&2
  exit 1
fi

case "$shard" in
  shell-1|shell-2|shell-3)
    # shell-2 and shell-3 run the classes of their lists; shell-1 every other class, so a new class runs somewhere.
    filters=()
    case "$shard" in
      shell-1) while IFS= read -r class; do filters+=(--filter-not-class "Codalus.Shell.Tests.$class"); done < <(classes_of eng/ci-shell-second-half.txt; classes_of eng/ci-shell-third.txt) ;;
      shell-2) while IFS= read -r class; do filters+=(--filter-class "Codalus.Shell.Tests.$class"); done < <(classes_of eng/ci-shell-second-half.txt) ;;
      shell-3) while IFS= read -r class; do filters+=(--filter-class "Codalus.Shell.Tests.$class"); done < <(classes_of eng/ci-shell-third.txt) ;;
    esac
    # Every test is listed as it ends, so a shard that stalls shows how far it got next to the memory lines above.
    dotnet test --project tests/Codalus.Shell.Tests --output detailed "${common[@]}" "${filters[@]}" >> "$console" 2>&1
    ;;
  debug-netcoredbg | debug-codalus)
    # The parity set under one debugger, whatever debug.adapter's default: netcoredbg, the fallback (after the others
    # shard, which ran it under the default), or Codalus IDE's CoreCLR adapter (ADR 0086; Linux arm64, which runs no
    # other shard), with its DAP log of every session in the results folder (uploaded when the shard fails; set above
    # for every shard).
    export CODALUS_DEBUG_ADAPTER="${shard#debug-}"
    export CODALUS_DEBUGHOST="$PWD/src/Codalus.Debugging.Host/bin/$configuration/net11.0/codalus-debughost.dll"
    # One test project at a time (each line's namespace names it), every one run whatever the one before did.
    projects=()
    while IFS= read -r line; do
      line="${line%%#*}"
      line="$(echo "$line" | tr -d '[:space:]')"
      [[ -z "$line" ]] && continue
      name="${line%()}"
      [[ "$name" != "$line" ]] && name="${name%.*}" # a method: its class
      project="${name%.*}"
      [[ " ${projects[*]-} " == *" $project "* ]] || projects+=("$project")
    done < eng/ci-debug-parity.txt
    status=0
    for project in "${projects[@]}"; do
      filters=()
      while IFS= read -r line; do
        line="${line%%#*}"
        line="$(echo "$line" | tr -d '[:space:]')"
        [[ "$line" == "$project".* ]] || continue
        if [[ "$line" == *"()" ]]; then filters+=(--filter-method "${line%()}"); else filters+=(--filter-class "$line"); fi
      done < eng/ci-debug-parity.txt
      dotnet test --project "tests/$project" --output detailed "${common[@]}" "${filters[@]}" >> "$console" 2>&1 || status=$?
    done
    exit "$status"
    ;;
  projects)
    # The job builds nothing for this shard (pipeline.yml): each project builds here, the ones the classes of
    # eng/ci-repo-scan.txt are in too, and every one runs whatever the one before did.
    listed=("${@:3}")
    if [[ ${#listed[@]} -eq 0 ]]; then
      echo "projects: no test project given" >&2
      exit 2
    fi
    scans=()
    while IFS= read -r line || [[ -n "$line" ]]; do
      line="${line%%#*}"
      line="$(echo "$line" | tr -d '[:space:]')"
      [[ -n "$line" ]] && scans+=("$line")
    done < eng/ci-repo-scan.txt
    status=0
    for class in "${scans[@]}"; do
      project="${class%.*}"
      [[ " ${listed[*]} " == *" $project "* ]] || listed+=("$project")
    done
    for project in "${listed[@]}"; do
      echo "== $project" >> "$console"
      if ! dotnet build "tests/$project" -c "$configuration" >> "$console" 2>&1; then
        status=1
        continue
      fi
      filters=()
      for class in "${scans[@]}"; do
        [[ "${class%.*}" == "$project" ]] && filters+=(--filter-class "$class")
      done
      # A project given whole runs whole, even when classes of it are listed for the scan.
      [[ " ${*:3} " == *" $project "* ]] && filters=()
      dotnet test --project "tests/$project" --output detailed "${common[@]}" ${filters[@]+"${filters[@]}"} >> "$console" 2>&1 || status=$?
    done
    exit "$status"
    ;;
  others)
    # The Codalus debugger's bundle for this machine's remote stand-ins (M58b, ADR 0094; the fake ssh on Linux and
    # macOS): RemoteCodalusTests copy it to them, and fail without it in CI. It builds in .work, apart from the solution.
    # And the two bundles a package offers as components, each debugging a real program where it is for: osx-x64 on
    # Apple silicon, with the x64 .NET runtime that starts the program under Rosetta 2 (DebuggerBundleTests), and
    # win-x86 on Windows, for a 32-bit .NET Framework program (NetFxDebuggerTests).
    case "$(uname -s)" in
      Linux) bash eng/get-codalus-debugger.sh ;;
      Darwin)
        bash eng/get-codalus-debugger.sh
        if [ "$(uname -m)" = arm64 ]; then
          bash eng/get-codalus-debugger.sh osx-x64
          bash eng/get-dotnet-x64.sh
        fi
        ;;
      MINGW* | MSYS* | CYGWIN*) bash eng/get-codalus-debugger.sh win-x86 ;;
    esac
    # The Shell tests' namespace is left out: that module runs no tests, which isn't a failure (exit code 8). The
    # Windows runner has four cores, where all the projects at once timed out at random, and three at a time still
    # starved a test now and then (a plugin host's start, a trace's start, Aspire's orchestrator check): two there.
    # The macOS runner (three cores, 7 GB) too: with every project at once, the fixtures' builds ran out of the
    # kernel's socket buffers (an MSBuild node's pipe write failed with ENOBUFS, "No buffer space available": MSB4166,
    # run 39893166475), and three unrelated tests stalled together until HangDump ended them (its second attempt).
    # The tests that write full core dumps run on their own afterwards: next to every other test process (a macOS
    # runner has 7 GB) createdump stalled past its timeout or wrote a truncated core.
    extra=()
    [[ "${RUNNER_OS:-}" == "Windows" || "${RUNNER_OS:-}" == "macOS" ]] && extra=(--max-parallel-test-modules 2)
    dumps=(Codalus.Debugging.Tests.CompanionTests Codalus.Debugging.Tests.JitDebuggingTests)
    without=()
    alone=()
    for class in "${dumps[@]}"; do without+=(--filter-not-class "$class"); alone+=(--filter-class "$class"); done
    # Both run whatever the first's outcome, and the shard fails if either did.
    status=0
    dotnet test --solution Codalus.slnx -c "$configuration" --no-build ${extra[@]+"${extra[@]}"} -- \
      "${hang[@]}" --filter-not-namespace Codalus.Shell.Tests "${without[@]}" --ignore-exit-code 8 >> "$console" 2>&1 || status=$?
    dotnet test --project tests/Codalus.Debugging.Tests "${common[@]}" "${alone[@]}" >> "$console" 2>&1 || status=$?
    exit "$status"
    ;;
  *)
    echo "Unknown shard: $shard" >&2
    exit 2
    ;;
esac
