using System.Reflection;
using Codalus.Benchmarks.Harness;
using Codalus.Benchmarks.Harness.Model;

namespace Codalus.Benchmarks.Harness.Tests;

public class GatesTests
{
    private static readonly MachineInfo s_machine = new("linux", "Ubuntu", "x64", "CPU", 4, 16L << 30, null, null, IsCi: true);

    private static ScenarioResult Result(string scenario, int day, params (string Metric, double[] Values)[] samples) =>
        Result("shell", scenario, day, cpu: "CPU", run: null, samples);

    private static ScenarioResult Result(string target, string scenario, int day, string cpu, string? run, params (string Metric, double[] Values)[] samples)
    {
        var result = new ScenarioResult
        {
            Target = target,
            Scenario = scenario,
            Machine = s_machine with { Cpu = cpu },
            StartedAt = DateTimeOffset.UnixEpoch.AddDays(day),
            Method = "instrumented",
            Run = run,
        };
        foreach (var (metric, values) in samples)
        {
            result.AddRange(metric, values);
        }

        return result.Summarize();
    }

    [Fact]
    public void The_repository_budgets_file_parses_and_covers_adr_0002()
    {
        var root = typeof(GatesTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "CodalusRepoRoot").Value!;
        var budgets = Gates.Load(Path.Combine(root, "benchmarks", "budgets.json"));

        Assert.Contains(budgets.Budgets, b => b is { Target: "shell", Metric: "startup_interactive_ms", Stat: "p50", Max: 800 });
        Assert.Contains(budgets.Budgets, b => b is { Target: "shell", Metric: "memory_idle_private_mb", Max: 250 });
        Assert.Equal(0.10, budgets.Regression.Size);
        Assert.Equal(0.20, budgets.Regression.Memory);
        Assert.Equal(3, budgets.Regression.MinComparableRuns);
        Assert.Equal(5, budgets.Regression.MinComparableLatencyRuns);
        Assert.Equal(3, budgets.Regression.LatencyNoiseSigmas);
        Assert.False(budgets.Regression.FailNormalized);
        Assert.Equal("startup_selfreported_ms", budgets.Regression.ReferenceMetric);

        // The everyday flows (M56) and the EF solution's open (#659) have no budgets until CI has measured them, and their
        // numbers gate nothing until then.
        Assert.Equal(["everyday", "open-solution-ef"], budgets.Regression.InformativeScenarios);
        Assert.DoesNotContain(budgets.Budgets, b => b.Scenario is "everyday" or "open-solution-ef");
    }

    [Fact]
    public void An_informative_scenario_is_compared_and_reported_but_never_fails()
    {
        var baseline = Enumerable.Range(1, 6).Select(i => Result("shell", "everyday", i, "EPYC", $"{i}", ("everyday_typing_stall_max_ms", [40 + (i % 3)]), ("memory_everyday_mb", [300]))).ToList();
        var current = new[] { Result("shell", "everyday", 9, "EPYC", null, ("everyday_typing_stall_max_ms", [400]), ("memory_everyday_mb", [600])) };

        // Ten times its runs' median, and memory doubled: both fail in a scenario that gates.
        Assert.All(Gates.Compare(new RegressionPolicy(), current, baseline), f => Assert.True(f.Failed));

        var informative = Gates.Compare(new RegressionPolicy { InformativeScenarios = ["everyday"] }, current, baseline);
        Assert.Equal(2, informative.Count);
        Assert.All(informative, f =>
        {
            Assert.False(f.Failed);
            Assert.True(f.Warning);
            Assert.EndsWith("; informative until it has budgets: never fails", f.Rule, StringComparison.Ordinal);
        });
        Assert.Contains("0 failed, 2 warning(s)", Gates.Format("Regression gate", informative), StringComparison.Ordinal);

        // Within its limits, it's reported as such; and the other scenarios still gate.
        var within = Assert.Single(Gates.Compare(new RegressionPolicy { InformativeScenarios = ["everyday"] }, [Result("shell", "everyday", 9, "EPYC", null, ("everyday_typing_stall_max_ms", [41]))], baseline));
        Assert.False(within.Failed || within.Warning);
        var coldStart = Enumerable.Range(1, 6).Select(i => Result("shell", "cold-start", i, "EPYC", $"{i}", ("startup_interactive_ms", [400 + (i % 3)]))).ToList();
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy { InformativeScenarios = ["everyday"] }, [Result("shell", "cold-start", 9, "EPYC", null, ("startup_interactive_ms", [900]))], coldStart)).Failed);
    }

    [Fact]
    public void Informative_warnings_are_annotated_last_as_one_per_os()
    {
        var policy = new RegressionPolicy { InformativeScenarios = ["everyday"] };
        GateFinding Warning(string os, string scenario, string metric) => new(os, "shell", scenario, metric, "p50", 200, 100, false, "rule") { Warning = true };
        var findings = new[]
        {
            Warning("windows", "everyday", "everyday_typing_stall_max_ms"),
            Warning("windows", "everyday", "everyday_build_stall_max_ms"),
            Warning("windows", "cold-start", "startup_interactive_ms"),
            Warning("linux", "everyday", "everyday_typing_stall_total_ms"),
            new GateFinding("linux", "shell", "cold-start", "startup_interactive_ms", "p50", 90, 100, false, "rule"),
        };

        Assert.Equal(
        [
            "::warning title=Benchmarks (windows)::shell cold-start startup_interactive_ms p50: 200.0 over 100.0 (rule)",
            "::warning title=Benchmarks (windows)::2 informative metric(s) over their limits, which never fail until they have budgets (the job summary's table): everyday everyday_typing_stall_max_ms p50, everyday everyday_build_stall_max_ms p50",
            "::warning title=Benchmarks (linux)::1 informative metric(s) over their limits, which never fail until they have budgets (the job summary's table): everyday everyday_typing_stall_total_ms p50",
        ], Gates.Annotations(policy, findings));
    }

    [Fact]
    public void Check_flags_values_over_budget()
    {
        var budgets = new BudgetFile([new Budget("shell", "cold-start", "startup_interactive_ms", "p50", 800)], new RegressionPolicy());
        var findings = Gates.Check(budgets, [Result("cold-start", 0, ("startup_interactive_ms", [900, 950, 1000]))]);

        var finding = Assert.Single(findings);
        Assert.True(finding.Failed);
        Assert.Equal(950, finding.Value);
    }

    [Fact]
    public void Compare_uses_the_median_of_previous_runs_and_noise_floors()
    {
        var baseline = new[]
        {
            Result("cold-start", 1, ("startup_interactive_ms", [400]), ("memory_idle_private_mb", [100])),
            Result("cold-start", 2, ("startup_interactive_ms", [420]), ("memory_idle_private_mb", [102])),
            Result("cold-start", 3, ("startup_interactive_ms", [900]), ("memory_idle_private_mb", [101])), // an outlier night
            Result("cold-start", 4, ("startup_interactive_ms", [415]), ("memory_idle_private_mb", [101])),
            Result("cold-start", 5, ("startup_interactive_ms", [425]), ("memory_idle_private_mb", [100])),
        };

        // 470 ms vs. a 420 ms median: +11.9% and 50 ms over the floor; the outlier night doesn't widen the noise band
        // (3 σ of the runs' median deviation, 5 ms, is 15 ms). Memory: +4%, within the gate.
        var regressed = Gates.Compare(new RegressionPolicy(), [Result("cold-start", 6, ("startup_interactive_ms", [470]), ("memory_idle_private_mb", [105]))], baseline);
        Assert.True(regressed.Single(f => f.Metric == "startup_interactive_ms").Failed);
        Assert.False(regressed.Single(f => f.Metric == "memory_idle_private_mb").Failed);

        // +20% of a tiny number is under the noise floor.
        var small = Gates.Compare(new RegressionPolicy(), [Result("cold-start", 4, ("startup_interactive_ms", [12]))], [Result("cold-start", 1, ("startup_interactive_ms", [10]))]);
        Assert.False(Assert.Single(small).Failed);
    }

    [Fact]
    public void Compare_gates_binary_size_at_five_percent_and_skips_first_launch_and_counts()
    {
        var baseline = Result("binary-size", 1, ("shell_zip_mb", [20]));
        var bigger = Gates.Compare(new RegressionPolicy(), [Result("binary-size", 2, ("shell_zip_mb", [21.5]))], [baseline]);
        Assert.True(Assert.Single(bigger).Failed);

        var ignored = Gates.Compare(
            new RegressionPolicy(),
            [Result("cold-start", 2, ("startup_interactive_ms_first", [2000]), ("process_count", [9]))],
            [Result("cold-start", 1, ("startup_interactive_ms_first", [500]), ("process_count", [2]))]);
        Assert.Empty(ignored);
    }

    [Fact]
    public void The_reference_applications_install_size_is_reported_but_never_fails()
    {
        // The 0.12.0 release run (41937217669) failed on VS Code's install_mb: 1044.6 MB over its 1032.5 MB limit.
        var baseline = Result("vscode", "binary-size", 1, "CPU", "1", ("install_mb", [983.3]));
        var finding = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("vscode", "binary-size", 2, "CPU", null, ("install_mb", [1044.6]))], [baseline]));
        Assert.False(finding.Failed);
        Assert.True(finding.Warning);
        Assert.EndsWith("; the reference application: never fails", finding.Rule, StringComparison.Ordinal);

        var accepted = Assert.Single(Gates.Compare(
            new RegressionPolicy(),
            [Result("vscode", "binary-size", 2, "CPU", null, ("install_mb", [1044.6]))],
            [],
            [new AcceptedValue("linux", "vscode", "binary-size", "install_mb", 983.3, s_epoch, "test")]));
        Assert.False(accepted.Failed);
        Assert.True(accepted.Warning);

        // The shell's own size still fails.
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 2, ("shell_mb", [421.4]))], [Result("binary-size", 1, ("shell_mb", [401.0]))])).Failed);
    }

    [Fact]
    public void P99_is_only_compared_with_enough_samples()
    {
        var few = Enumerable.Repeat(10.0, 5).Append(100).ToArray();
        Assert.DoesNotContain(Gates.Compare(new RegressionPolicy(), [Result("self-driven", 2, ("selfdriven_typing_ms", few))], [Result("self-driven", 1, ("selfdriven_typing_ms", [10, 10]))]), f => f.Stat == "p99");

        var many = Enumerable.Repeat(10.0, 30).ToArray();
        Assert.Contains(Gates.Compare(new RegressionPolicy(), [Result("self-driven", 2, ("selfdriven_typing_ms", many))], [Result("self-driven", 1, ("selfdriven_typing_ms", many))]), f => f.Stat == "p99");
    }

    private static readonly DateOnly s_epoch = DateOnly.FromDateTime(DateTime.UnixEpoch);

    private static AcceptedValue Accepted(string metric, double value, int day, string? cpu = null, string scenario = "binary-size") =>
        new("linux", "shell", scenario, metric, value, s_epoch.AddDays(day), "test") { Cpu = cpu };

    [Fact]
    public void The_repository_accepted_values_parse_and_each_says_why()
    {
        var root = typeof(GatesTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "CodalusRepoRoot").Value!;
        var accepted = Gates.LoadAccepted(Path.Combine(root, "benchmarks", "accepted.json"));

        Assert.All(accepted, a =>
        {
            Assert.True(a.Os is "linux" or "windows" or "macos", a.Os);
            Assert.False(string.IsNullOrWhiteSpace(a.Reason));
            Assert.True(a.Value > 0);
            Assert.True(a.Stat is "p50" or "p99", a.Stat); // the stats the gate compares
        });
        Assert.Contains(accepted, a => a is { Os: "linux", Target: "shell", Scenario: "binary-size", Metric: "lshost_mb" } && Math.Abs(a.Value - 93.5) < 0.05);
        Assert.Contains(accepted, a => a is { Os: "windows", Metric: "lshost_mb" } && Math.Abs(a.Value - 92.6) < 0.05);
        Assert.Contains(accepted, a => a is { Os: "macos", Metric: "pluginhost_mb" } && Math.Abs(a.Value - 4.7) < 0.05);
        // The 0.3.0 release's content (M40–M47, M34g), each OS's shell, build host and markup host.
        foreach (var os in new[] { "linux", "windows", "macos" })
        {
            foreach (var metric in new[] { "shell_mb", "shell_zip_mb", "buildhost_mb", "markuphost_mb" })
            {
                Assert.Contains(accepted, a => a.Os == os && a.Metric == metric && a.Date == new DateOnly(2026, 10, 18) && a.Commit is not null && a.Run is not null);
            }
        }
        // The first real-scrolling numbers (the scroll benchmark didn't move the text before 0.12.0): p50 and p99 per OS.
        foreach (var os in new[] { "linux", "windows", "macos" })
        {
            foreach (var stat in new[] { "p50", "p99" })
            {
                Assert.Contains(accepted, a => a is { Scenario: "self-driven", Metric: "selfdriven_scroll_frame_ms", Run: "41446543050", Cpu: not null } && a.Os == os && a.Stat == stat);
            }
        }
        // binary-size without Native AOT's symbols (ADR 0002, 2026-11-05): 0.12.0's release run re-sets Linux's and macOS's shell.
        foreach (var os in new[] { "linux", "macos" })
        {
            foreach (var metric in new[] { "shell_mb", "shell_zip_mb" })
            {
                Assert.Contains(accepted, a => a is { Scenario: "binary-size", Run: "42005574912", Commit: "014cb5b4" } && a.Os == os && a.Metric == metric && a.Date == new DateOnly(2026, 11, 5));
            }
        }

        Assert.Empty(Gates.LoadAccepted(Path.Combine(root, "benchmarks", "no-such-file.json")));
    }

    [Fact]
    public void The_symbol_inflated_size_runs_no_longer_leave_the_shell_room_to_grow()
    {
        var root = typeof(GatesTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "CodalusRepoRoot").Value!;
        var accepted = Gates.LoadAccepted(Path.Combine(root, "benchmarks", "accepted.json"));
        // The newest accepted size counts: 355.5 MB, with the portable remote hosts (1.2.0, #596, release run 46950573966),
        // which took over from 1.1.0's 306.5 MB of 2026-11-28 (the Codalus debugger's two Android bundles), itself over
        // 0.13.0's 270.2 MB of 2026-11-12 (M58b's two Linux bundles) and 0.12.0's 232.7 MB of 2026-11-05, the first
        // without the symbols.
        var day = new DateOnly(2026, 12, 2).DayNumber - s_epoch.DayNumber;
        // 0.11.0's release run counted codalus.dbg: 419.2 MB, against which up to 440 MB would have passed.
        ScenarioResult[] earlier = [Result("binary-size", day - 31, ("shell_mb", [419.249]))];

        Assert.False(Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", day + 1, ("shell_mb", [356.0]))], earlier, accepted)).Failed);
        var grown = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", day + 1, ("shell_mb", [375.0]))], earlier, accepted));
        Assert.True(grown.Failed);
        Assert.Contains("the value accepted on 2026-12-02 (355.5)", grown.Rule, StringComparison.Ordinal);
    }

    [Fact]
    public void An_accepted_value_replaces_the_runs_before_it_until_newer_runs_exist()
    {
        var before = Result("binary-size", 1, ("lshost_mb", [73.9]));
        var accepted = new[] { Accepted("lshost_mb", 93.5, day: 2) };

        // Without it, the language host is 26% over its only run.
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 3, ("lshost_mb", [93.5]))], [before])).Failed);

        var same = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 3, ("lshost_mb", [93.5]))], [before], accepted));
        Assert.False(same.Failed);
        Assert.Contains("accepted", same.Rule, StringComparison.Ordinal);

        // Still strict: 6% over the accepted value fails.
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 3, ("lshost_mb", [99.2]))], [before], accepted)).Failed);

        // A newer run takes over from the accepted value, and the runs before it still don't count.
        var newer = Result("binary-size", 4, ("lshost_mb", [80]));
        var overNewer = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 5, ("lshost_mb", [93.5]))], [before, newer], accepted));
        Assert.True(overNewer.Failed);
        Assert.Contains("median of 1 run(s) (80.0)", overNewer.Rule, StringComparison.Ordinal);

        // An acceptance older than every run changes nothing.
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 3, ("lshost_mb", [93.5]))], [before], [Accepted("lshost_mb", 93.5, day: -1)])).Failed);
    }

    [Fact]
    public void A_latency_accepted_on_another_os_release_is_no_reference()
    {
        // The 0.13.0 release run on macOS (43700514486): file_highlight_ms accepted at 3883 on 2026-10-20 (macOS 15), the
        // run on macOS 26 measured 5390 with one earlier run on that release, and failed against the old acceptance.
        ScenarioResult On(string os, int day, string? run, double value)
        {
            var result = Result("shell", "editor-100k", day, "Apple M1 (Virtual)", run, ("file_highlight_ms", Enumerable.Repeat(value, 5).ToArray()));
            return result with { Machine = result.Machine with { OsVersion = os } };
        }

        var accepted = new[] { Accepted("file_highlight_ms", 3883, day: 1, cpu: "Apple M1 (Virtual)", scenario: "editor-100k") };
        var earlier = new[] { On("Darwin 24.6.0 Darwin Kernel Version 24.6.0", 2, "2", 3900), On("Darwin 25.7.0 Darwin Kernel Version 25.7.0", 3, "3", 5200) };
        var current = On("Darwin 25.7.0 Darwin Kernel Version 25.7.0", 4, null, 5390);
        var finding = Assert.Single(Gates.Compare(new RegressionPolicy(), [current], earlier, accepted), f => f.Stat == "p50");
        Assert.False(finding.Failed);
        Assert.DoesNotContain("accepted", finding.Rule, StringComparison.Ordinal); // the run on macOS 26 is its reference

        // On the release it was accepted on, it is still the reference, and 5390 is over it.
        var old = On("Darwin 24.6.0 Darwin Kernel Version 24.6.0", 4, null, 5390);
        var onOld = Assert.Single(Gates.Compare(new RegressionPolicy(), [old], [earlier[0]], accepted), f => f.Stat == "p50");
        Assert.True(onOld.Failed);
        Assert.Contains("the value accepted on", onOld.Rule, StringComparison.Ordinal);

        // An entry that names its release needs no run after it.
        var named = new[] { accepted[0] with { OsRelease = "Darwin 24" } };
        Assert.DoesNotContain(Gates.Compare(new RegressionPolicy(), [current], [], named), f => f.Failed); // no reference on this release yet
    }

    [Fact]
    public void Of_two_values_accepted_on_the_same_day_the_later_in_the_file_counts()
    {
        // A baseline accepted in the morning and the fix's lower value accepted the same afternoon (the scroll, 2026-11-02).
        var before = Result("binary-size", 1, ("lshost_mb", [73.9]));
        var accepted = new[] { Accepted("lshost_mb", 93.5, day: 2), Accepted("lshost_mb", 80, day: 2) };
        var compared = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 3, ("lshost_mb", [93.5]))], [before], accepted));
        Assert.True(compared.Failed);
        Assert.Contains("(80.0)", compared.Rule, StringComparison.Ordinal);

        // A newer date still wins wherever it is in the file.
        var newest = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("binary-size", 4, ("lshost_mb", [93.5]))], [before], [Accepted("lshost_mb", 93.5, day: 3), .. accepted]));
        Assert.False(newest.Failed);
    }

    [Fact]
    public void Latency_and_memory_compare_with_runs_on_the_same_cpu()
    {
        const string fast = "AMD EPYC 9V45 96-Core Processor";
        const string slow = "AMD EPYC 7763 64-Core Processor";
        var baseline = new[]
        {
            Result("shell", "cold-start", 1, fast, "1", ("startup_interactive_ms", [220]), ("memory_idle_private_mb", [200])),
            Result("shell", "cold-start", 2, fast, "2", ("startup_interactive_ms", [225]), ("memory_idle_private_mb", [201])),
            Result("shell", "cold-start", 3, fast, "3", ("startup_interactive_ms", [215]), ("memory_idle_private_mb", [199])),
            Result("shell", "cold-start", 4, fast, "4", ("startup_interactive_ms", [222]), ("memory_idle_private_mb", [200])),
            Result("shell", "cold-start", 5, fast, "5", ("startup_interactive_ms", [218]), ("memory_idle_private_mb", [201])),
            Result("shell", "cold-start", 6, slow, "6", ("startup_interactive_ms", [320]), ("memory_idle_private_mb", [240])),
            Result("shell", "cold-start", 7, slow, "7", ("startup_interactive_ms", [330]), ("memory_idle_private_mb", [242])),
            Result("shell", "cold-start", 8, slow, "8", ("startup_interactive_ms", [325]), ("memory_idle_private_mb", [238])),
            Result("shell", "cold-start", 9, slow, "9", ("startup_interactive_ms", [322]), ("memory_idle_private_mb", [239])),
            Result("shell", "cold-start", 10, slow, "10", ("startup_interactive_ms", [328]), ("memory_idle_private_mb", [241])),
        };

        // The slow runner's 330 ms is no regression against the slow runs (the median of all ten would fail it).
        var onSlow = Gates.Compare(new RegressionPolicy(), [Result("shell", "cold-start", 11, slow, null, ("startup_interactive_ms", [330]), ("memory_idle_private_mb", [240]))], baseline);
        Assert.All(onSlow, f => Assert.False(f.Failed || f.Warning));
        Assert.Contains("median of 5 run(s) on this CPU and OS (325.0)", onSlow.Single(f => f.Metric == "startup_interactive_ms").Rule, StringComparison.Ordinal);

        // On the fast runner, 270 ms is 23% over its own runs and fails; memory too. Windows pads and capitalizes CPU names.
        var onFast = Gates.Compare(new RegressionPolicy(),
            [Result("shell", "cold-start", 11, "  AMD EPYC 9V45 96-CORE PROCESSOR   ", null, ("startup_interactive_ms", [270]), ("memory_idle_private_mb", [230]))], baseline);
        Assert.All(onFast, f => Assert.True(f.Failed));
    }

    /// <summary>
    /// ADR 0002, amendment 2026-10-27: latency fails only over its threshold and 3 σ of the same CPU's runs, from 5 of them.
    /// The runs here are the Mac's cold start on CI (Apple M1 (Virtual), the 10 master runs from 2026-10-18 to 2026-10-26):
    /// 1020 ms failed 0.8.0's release run (40423773696) at +10%, inside the runner's own spread.
    /// </summary>
    [Fact]
    public void Latency_fails_only_outside_the_spread_of_its_runs_and_from_five_of_them()
    {
        double[] mac = [633, 912, 891, 698, 754, 1030, 727, 401, 407, 903];
        var baseline = mac.Select((v, i) => Result("shell", "cold-start", i + 1, "Apple M1 (Virtual)", $"{i + 1}", ("startup_interactive_ms", [v]))).ToList();
        GateFinding Gate(double value, int runs = 10, RegressionPolicy? policy = null) =>
            Assert.Single(Gates.Compare(policy ?? new RegressionPolicy(), [Result("shell", "cold-start", 20, "Apple M1 (Virtual)", null, ("startup_interactive_ms", [value]))], baseline.TakeLast(runs).ToList()));

        // The median is 740.5 ms and σ (1.4826 × the median deviation, 156.5) 232 ms: the limit is 740.5 + 3 σ, not 814.6.
        var noise = Gate(1020);
        Assert.False(noise.Failed);
        Assert.Equal(1437, noise.Limit, 0);
        Assert.Contains("3 σ of their spread", noise.Rule, StringComparison.Ordinal);
        Assert.True(Gate(1500).Failed);

        // The fixed threshold alone (the band off) failed it.
        Assert.True(Gate(1020, policy: new RegressionPolicy { LatencyNoiseSigmas = 0 }).Failed);

        // A quiet metric keeps its +10%: σ is under it.
        var quiet = Enumerable.Range(1, 6).Select(i => Result("shell", "self-driven", i, "EPYC", $"{i}", ("selfdriven_typing_ms", [44 + (i % 2)]))).ToList();
        var typing = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("shell", "self-driven", 9, "EPYC", null, ("selfdriven_typing_ms", [54]))], quiet), f => f.Stat == "p50");
        Assert.True(typing.Failed);
        Assert.DoesNotContain("σ", typing.Rule, StringComparison.Ordinal);

        // With 3 or 4 runs on the CPU the spread isn't known yet: latency over the limit warns; memory still fails from 3.
        var early = Gate(3000, runs: 4);
        Assert.False(early.Failed);
        Assert.True(early.Warning);
        Assert.Contains("fewer than 5 runs on this CPU and OS", early.Rule, StringComparison.Ordinal);
        var memory = Enumerable.Range(1, 3).Select(i => Result("shell", "cold-start", i, "EPYC", $"{i}", ("memory_idle_ws_mb", [240]))).ToList();
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("shell", "cold-start", 9, "EPYC", null, ("memory_idle_ws_mb", [280]))], memory)).Failed);
    }

    [Fact]
    public void Fewer_than_three_runs_on_the_cpu_warn_instead_of_failing()
    {
        var baseline = new[]
        {
            Result("shell", "editor-100k", 1, "EPYC 7763", "1", ("memory_file_private_mb", [810])),
            Result("shell", "editor-100k", 2, "EPYC 7763", "2", ("memory_file_private_mb", [835])),
            Result("shell", "editor-100k", 3, "Xeon 8573C", "3", ("memory_file_private_mb", [880])),
        };

        // 940 MB on a runner with a bigger L3: 12.6% over the median of the runs, none of them on this CPU.
        var finding = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("shell", "editor-100k", 4, "Xeon 6973P-C", null, ("memory_file_private_mb", [940]))], baseline));
        Assert.False(finding.Failed);
        Assert.True(finding.Warning);
        Assert.Contains("fewer than 3 runs on this CPU and OS", finding.Rule, StringComparison.Ordinal);
        Assert.Contains("| warn |", Gates.Format("Regression gate", [finding]), StringComparison.Ordinal);
        Assert.Contains("0 failed, 1 warning(s)", Gates.Format("Regression gate", [finding]), StringComparison.Ordinal);

        // A run and its confirmations are one run: three results on this CPU, but from one run, still only warn.
        var oneRun = Enumerable.Range(0, 3).Select(i => Result("shell", "editor-100k", 3, "Xeon 6973P-C", "3", ("memory_file_private_mb", [880 + i]))).ToList();
        var confirmed = Assert.Single(Gates.Compare(new RegressionPolicy(), [Result("shell", "editor-100k", 4, "Xeon 6973P-C", null, ("memory_file_private_mb", [990]))], oneRun));
        Assert.True(confirmed.Warning);
        Assert.False(confirmed.Failed);
    }

    [Fact]
    public void Runs_on_another_os_release_are_not_a_baseline_for_memory_and_latency()
    {
        // The 0.13.0 release run (43640881179): its Linux runner moved from Ubuntu 24.04 to 26.04, and the large file's
        // shell memory, 3% over the 0.12.0 release run's, was 10.8% over the median of the runs on 24.04 and failed.
        ScenarioResult On(string os, int day, string? run, double value)
        {
            var result = Result("shell", "editor-100k", day, "AMD EPYC 7763 64-Core Processor", run, ("memory_file_shell_private_mb", [value]));
            return result with { Machine = result.Machine with { OsVersion = os } };
        }

        var baseline = new[] { On("Ubuntu 24.04.5 LTS", 1, "1", 345), On("Ubuntu 24.04.5 LTS", 2, "2", 351), On("Ubuntu 24.04.5 LTS", 3, "3", 356) };
        var current = On("Ubuntu 26.04.1 LTS", 9, null, 389);
        var finding = Assert.Single(Gates.Compare(new RegressionPolicy(), [current], baseline));
        Assert.False(finding.Failed);
        Assert.True(finding.Warning);
        Assert.Contains("fewer than 3 runs on this CPU and OS", finding.Rule, StringComparison.Ordinal);

        // The same runs on the same release (a point release apart) still gate it.
        var later = new[] { On("Ubuntu 26.04.1 LTS", 1, "1", 345), On("Ubuntu 26.04.2 LTS", 2, "2", 351), On("Ubuntu 26.04.1 LTS", 3, "3", 356) };
        Assert.True(Assert.Single(Gates.Compare(new RegressionPolicy(), [current], later)).Failed);
    }

    [Theory]
    [InlineData("Ubuntu 26.04.1 LTS", "Ubuntu 26.04")]
    [InlineData("Ubuntu 24.04.5 LTS", "Ubuntu 24.04")]
    [InlineData("Microsoft Windows 10.0.26100", "Microsoft Windows 10.0.26100")]
    [InlineData("Darwin 24.6.0 Darwin Kernel Version 24.6.0: Mon Jul 14 11:30:40 PDT 2025; root:xnu-11417.140.69~1/RELEASE_ARM64_T8103", "Darwin 24")]
    [InlineData("macOS 26.7.2", "macOS 26")]
    [InlineData("macOS 26.6.2", "macOS 26")]
    [InlineData("Ubuntu", "Ubuntu")]
    public void An_os_release_drops_what_a_point_release_changes(string description, string release) =>
        Assert.Equal(release, Gates.OsRelease(description));

    [Fact]
    public void Latency_on_another_cpu_is_normalized_by_the_reference_application_of_the_same_run()
    {
        // Three runs on a fast CPU: VS Code starts in 1150 ms, Codalus highlights the file in 1600 ms (× 1.39).
        var baseline = new List<ScenarioResult>();
        foreach (var (run, vscode, shell) in new[] { ("1", 1150.0, 1600.0), ("2", 1200.0, 1680.0), ("3", 1140.0, 1580.0) })
        {
            var day = int.Parse(run, System.Globalization.CultureInfo.InvariantCulture);
            baseline.Add(Result("vscode", "cold-start", day, "fast", run, ("startup_selfreported_ms", [vscode])));
            baseline.Add(Result("shell", "editor-100k", day, "fast", run, ("file_highlight_ms", [shell])));
        }

        ScenarioResult[] Current(double vscode, double shell) =>
        [
            Result("vscode", "cold-start", 9, "slow", null, ("startup_selfreported_ms", [vscode])),
            Result("shell", "editor-100k", 9, "slow", null, ("file_highlight_ms", [shell])),
        ];

        // A slower runner: VS Code +30%, Codalus +30%. Normalized, nothing changed; VS Code itself is never failed.
        var slower = Gates.Compare(new RegressionPolicy(), Current(1500, 2080), baseline);
        var highlight = slower.Single(f => f.Metric == "file_highlight_ms");
        Assert.False(highlight.Failed || highlight.Warning);
        Assert.Contains("normalized by vscode startup_selfreported_ms", highlight.Rule, StringComparison.Ordinal);
        var reference = slower.Single(f => f.Target == "vscode");
        Assert.False(reference.Failed);
        Assert.True(reference.Warning);
        Assert.Contains("never fails", reference.Rule, StringComparison.Ordinal);

        // Codalus 25% slower than VS Code's ratio: a warning (no runs on this CPU), and a failure only when asked for.
        var regressed = Gates.Compare(new RegressionPolicy(), Current(1500, 2600), baseline).Single(f => f.Metric == "file_highlight_ms");
        Assert.True(regressed.Warning);
        Assert.False(regressed.Failed);
        Assert.True(Gates.Compare(new RegressionPolicy { FailNormalized = true }, Current(1500, 2600), baseline).Single(f => f.Metric == "file_highlight_ms").Failed);
        Assert.False(Gates.Compare(new RegressionPolicy { FailNormalized = true }, Current(1500, 2600), baseline.Skip(2).ToList()).Single(f => f.Metric == "file_highlight_ms").Failed);
    }

    [Fact]
    public void Binary_size_stays_strict_with_one_run_on_another_cpu()
    {
        var finding = Assert.Single(Gates.Compare(new RegressionPolicy(),
            [Result("shell", "binary-size", 2, "other", null, ("markuphost_mb", [3.6]))],
            [Result("shell", "binary-size", 1, "CPU", "1", ("markuphost_mb", [3.3]))]));
        Assert.True(finding.Failed);
        Assert.False(finding.Warning);
    }

    [Fact]
    public void Baseline_results_belong_to_the_run_of_their_first_folder()
    {
        var dir = Directory.CreateTempSubdirectory("codalus-bench-").FullName;
        try
        {
            var result = Result("binary-size", 1, ("shell_mb", [100]));
            var file = Path.Combine(dir, "38616576687", "linux", "shell", "binary-size.json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(result, ResultsJsonContext.Default.ScenarioResult));
            File.WriteAllText(Path.Combine(dir, "loose.json"), System.Text.Json.JsonSerializer.Serialize(result, ResultsJsonContext.Default.ScenarioResult));

            var loaded = Gates.LoadAll(dir);
            Assert.Contains(loaded, r => r.Run == "38616576687");
            Assert.Contains(loaded, r => r.Run is null);
            Assert.DoesNotContain("38616576687", File.ReadAllText(file), StringComparison.Ordinal); // the run isn't stored
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
