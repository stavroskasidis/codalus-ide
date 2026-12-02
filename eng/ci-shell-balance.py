#!/usr/bin/env python3
"""Rebalances CI's three Shell test shards (eng/ci-test.sh shell-1, shell-2, shell-3) from a run's own test times.

shell-2 runs the classes of eng/ci-shell-second-half.txt, shell-3 those of eng/ci-shell-third.txt, and shell-1 every
other class, so every new class lands in shell-1 and it grows until someone rebalances (by hand four times; 30 minutes
on Linux against shell-2's 10 on 2026-12-01, the step every Linux-only pull request waited on). This
reads every test's time from the Shell shards' detailed output in a run's job logs, on each OS (Linux and Windows run
the shards on separate runners, macOS one after another in `test (macos-latest, all)`), and moves as few classes as it
takes to:

  - even out the Linux shards, which every pull request waits on (ADR 0028, update 2026-11-13), then Windows';
  - keep each shard well inside its step's limit on every OS (pipeline.yml: 40 minutes on Linux and Windows; on macOS
    60 for shell-1 and 30 for shell-2 and shell-3), with room for a slow runner.

The Shell tests run one at a time in practice (Avalonia's headless dispatcher: a shard's summed test times are its
step's time to within a minute), so a shard's time is the sum of its classes'. A class with no time (new, or skipped
on that OS) counts as 0 there.

Usage: eng/ci-shell-balance.py <run id>... [--write]
  <run id>  pipeline runs whose Shell shards passed on every OS (develop's nightlies, pull requests that tested every
            OS); a class's time on an OS is its average over the runs, which evens out a slow runner. Read with gh
  --write   rewrite the two lists' class lines (their comments stay); without it, only prints the plan
"""
import collections
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LISTS = {"shell-2": "eng/ci-shell-second-half.txt", "shell-3": "eng/ci-shell-third.txt"}
SHARDS = ("shell-1", "shell-2", "shell-3")
OSES = ("Linux", "Windows", "macOS")
# Each step's limit in minutes (pipeline.yml), and how much of it a shard may fill on a typical runner: a slow runner
# has taken 1.3 times as long (docs/ci-flakes.md, Windows shell-1 and macOS smoke). macOS's 30-minute steps get less:
# its runners went silent 35 to 45 minutes into a step, which is why they stop at 30 (pipeline.yml).
LIMITS = {"Linux": (40, 40, 40), "Windows": (40, 40, 40), "macOS": (60, 30, 30)}
FILL = {"Linux": (0.75, 0.75, 0.75), "Windows": (0.75, 0.75, 0.75), "macOS": (0.75, 0.67, 0.67)}
# A move costs this many seconds of imbalance: the plan moves a class only for a real gain, so the lists stay stable.
MOVE_COST = 5.0

LINE = re.compile(r"(?:passed|failed)\x1b\[m Codalus\.Shell\.Tests\.([A-Za-z0-9_]+)\.\S.*? \x1b\[90m\(([^)]*)\)")
STEP = re.compile(r"##\[group\]Run bash eng/ci-test\.sh (\S+)")


def milliseconds(text):
    units = {"ms": 1, "s": 1000, "m": 60000, "h": 3600000}
    return sum(int(value) * units[unit] for value, unit in re.findall(r"(\d+)(ms|s|m|h)", text))


def gh(path):
    return subprocess.run(["gh", "api", path], check=True, capture_output=True, text=True).stdout


def class_times(run_ids):
    """Each OS's average seconds per Shell test class over the runs, from their Shell shard jobs."""
    totals = {os_name: collections.Counter() for os_name in OSES}
    for run_id in run_ids:
        for os_name, counter in run_class_times(run_id).items():
            totals[os_name].update(counter)
    return {o: {name: seconds / len(run_ids) for name, seconds in totals[o].items()} for o in OSES}


def run_class_times(run_id):
    """Each OS's seconds per Shell test class in one run."""
    jobs = json.loads(gh(f"repos/{{owner}}/{{repo}}/actions/runs/{run_id}/jobs?per_page=100"))["jobs"]
    times = {os_name: collections.Counter() for os_name in OSES}
    seen = set()
    for job in jobs:
        match = re.fullmatch(r"test \((ubuntu-latest|windows-latest|macos-latest), (shell-[123]|all)\)", job["name"])
        if not match or job["conclusion"] != "success":
            continue
        os_name = {"ubuntu-latest": "Linux", "windows-latest": "Windows", "macos-latest": "macOS"}[match.group(1)]
        log = gh(f"repos/{{owner}}/{{repo}}/actions/jobs/{job['id']}/logs")
        shard = match.group(2) if match.group(2) != "all" else None
        for line in log.splitlines():
            step = STEP.search(line)
            if step:
                shard = step.group(1)
                continue
            test = LINE.search(line)
            if test and shard in SHARDS:
                times[os_name][test.group(1)] += milliseconds(test.group(2)) / 1000
                seen.add((os_name, shard))
    missing = [f"{o} {s}" for o in OSES for s in SHARDS if (o, s) not in seen]
    if missing:
        sys.exit(f"Run {run_id} has no passing test times for: {', '.join(missing)}. Use runs whose Shell shards passed on "
                 "every OS.")
    return times


def read_list(path):
    classes = []
    with open(os.path.join(ROOT, path)) as f:
        for line in f:
            name = line.split("#", 1)[0].strip()
            if name:
                classes.append(name)
    return classes


def write_list(path, classes):
    with open(os.path.join(ROOT, path)) as f:
        comments = [line for line in f if line.lstrip().startswith("#") or not line.strip()]
    while comments and not comments[-1].strip():
        comments.pop()
    with open(os.path.join(ROOT, path), "w") as f:
        f.writelines(comments)
        f.writelines(f"{name}\n" for name in sorted(classes))


def loads(assignment, times):
    result = {o: [0.0, 0.0, 0.0] for o in OSES}
    for name, shard in assignment.items():
        for o in OSES:
            result[o][shard] += times[o].get(name, 0.0)
    return result


def cost(assignment, original, times):
    load = loads(assignment, times)
    # The Linux shards first, then Windows': the longest shard over the even share, in seconds.
    score = 0.0
    for o, weight in (("Linux", 1.0), ("Windows", 0.2)):
        score += weight * max(load[o])
    # A shard past its share of its step's limit, on any OS, outweighs any evenness.
    for o in OSES:
        for s in range(3):
            over = load[o][s] - LIMITS[o][s] * 60 * FILL[o][s]
            if over > 0:
                score += 10 * over
    score += MOVE_COST * sum(1 for name in assignment if assignment[name] != original[name])
    return score


def balance(original, times):
    assignment = dict(original)
    best = cost(assignment, original, times)
    names = sorted(assignment, key=lambda n: -max(times[o].get(n, 0.0) for o in OSES))
    improved = True
    while improved:
        improved = False
        # Single moves, then swaps of two classes between shards: the first that lowers the cost is kept.
        for name in names:
            here = assignment[name]
            for there in range(3):
                if there == here:
                    continue
                assignment[name] = there
                score = cost(assignment, original, times)
                if score < best - 1e-9:
                    best, here, improved = score, there, True
                else:
                    assignment[name] = here
        for i, a in enumerate(names):
            for b in names[i + 1:]:
                if assignment[a] == assignment[b]:
                    continue
                assignment[a], assignment[b] = assignment[b], assignment[a]
                score = cost(assignment, original, times)
                if score < best - 1e-9:
                    best, improved = score, True
                else:
                    assignment[a], assignment[b] = assignment[b], assignment[a]
    return assignment


def describe(title, assignment, times):
    load = loads(assignment, times)
    print(title)
    for o in OSES:
        cells = ", ".join(f"{SHARDS[s]} {load[o][s] / 60:4.1f}" for s in range(3))
        print(f"  {o:8} {cells}  (minutes)")


def main():
    args = [a for a in sys.argv[1:] if not a.startswith("--")]
    if not args:
        sys.exit(__doc__)
    times = class_times(args)
    second, third = read_list(LISTS["shell-2"]), read_list(LISTS["shell-3"])
    every = set().union(*(t.keys() for t in times.values())) | set(second) | set(third)
    original = {name: 1 if name in second else 2 if name in third else 0 for name in every}
    assignment = balance(original, times)
    describe("Now:", original, times)
    describe("Balanced:", assignment, times)
    moved = sorted(n for n in assignment if assignment[n] != original[n])
    for name in moved:
        seconds = " ".join(f"{o} {times[o].get(name, 0):.0f} s" for o in OSES)
        print(f"  {name}: {SHARDS[original[name]]} -> {SHARDS[assignment[name]]} ({seconds})")
    if not moved:
        print("Nothing to move.")
    if "--write" in sys.argv and moved:
        for shard, path in LISTS.items():
            index = SHARDS.index(shard)
            write_list(path, [n for n in assignment if assignment[n] == index and n in every])
        print(f"Wrote {LISTS['shell-2']} and {LISTS['shell-3']}: add a comment there saying from which runs.")


if __name__ == "__main__":
    main()
