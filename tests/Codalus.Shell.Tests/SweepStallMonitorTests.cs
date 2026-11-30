using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Codalus.Shell.Infrastructure;

namespace Codalus.Shell.Tests;

/// <summary>
/// The stall monitor of the command sweep (and of the tests that use it) measures the UI thread only. It timed the
/// thread pool's queue as well, so a pool busy with blocking work read as a stalled UI thread: HotReloadRestartTests
/// failed on Linux CI with 790 and 966 ms while the UI thread answered within 60 ms.
/// </summary>
/// <remarks>It blocks the thread pool for a while, so it runs alone, after the tests that run in parallel.</remarks>
[Collection(PoolBlockingTests.Name)]
public sealed class SweepStallMonitorTests
{
    [AvaloniaFact]
    public async Task A_busy_thread_pool_is_not_a_stalled_UI_thread_and_a_blocked_UI_thread_is()
    {
        var stall = new SmokeTest.SweepStallMonitor();
        try
        {
            await PumpForAsync(TimeSpan.FromMilliseconds(200));
            stall.Reset();

            // Every pool thread blocked for 1.5 s, and more work queued behind them (ending process trees, waiting for
            // a program's output): the pool adds threads slowly, so a continuation queued there waits about that long.
            using var release = new ManualResetEventSlim();
            var phase = Stopwatch.StartNew();
            var blockers = Enumerable.Range(0, Environment.ProcessorCount * 4).Select(_ => Task.Run(() => release.Wait(TimeSpan.FromSeconds(10)))).ToArray();
            long released = 0;
            var releaser = new Thread(() =>
            {
                Thread.Sleep(1500);
                Interlocked.Exchange(ref released, phase.ElapsedMilliseconds);
                release.Set();
            }) { IsBackground = true };
            releaser.Start();
            await PumpForAsync(TimeSpan.FromMilliseconds(1800));
            await Task.WhenAll(blockers);
            var unblocked = phase.ElapsedMilliseconds;
            await PumpForAsync(TimeSpan.FromMilliseconds(100));

            // A 5.1 s stall here in a full local run (4 cores, every shell test before it) that passes alone: the
            // releaser's wake-up and the phase's length say whether the whole process was starved or the UI thread ran
            // something, and the job and GC pause what (docs/ci-flakes.md).
            Assert.True(stall.MaxMilliseconds < 500,
                $"A busy thread pool read as a UI stall of {stall.MaxMilliseconds:0} ms ({stall.GcPauseOfMaxMilliseconds:0} ms of it GC; the UI thread ran {stall.JobOfMax ?? "nothing sampled"}; "
                + $"{stall.Probes} probe(s)). The releaser woke after {Interlocked.Read(ref released)} ms of its 1500, the blockers ended after {unblocked} ms and the phase took {phase.ElapsedMilliseconds} ms; "
                + $"the pool has {ThreadPool.ThreadCount} thread(s) and {ThreadPool.PendingWorkItemCount} queued item(s) on {Environment.ProcessorCount} core(s).");

            // The UI thread itself blocked: that is a stall.
            stall.Reset();
            Assert.Null(BlockUntilMeasured(stall, 700));
            await PumpUntilRecordedAsync(stall);
            Assert.True(stall.MaxMilliseconds >= 400, $"The UI thread was blocked for 700 ms, but the monitor saw {stall.MaxMilliseconds:0} ms.");
        }
        finally
        {
            stall.Stop();
        }
    }

    [AvaloniaFact]
    public async Task A_stall_names_the_posted_job_the_UI_thread_spent_it_on()
    {
        var stall = new SmokeTest.SweepStallMonitor();
        try
        {
            await PumpForAsync(TimeSpan.FromMilliseconds(200));
            stall.Reset();

            // Posted from another thread, as a workbench event's handler is: a job of the dispatcher's queue.
            var clock = Stopwatch.StartNew();
            var ui = Environment.CurrentManagedThreadId;
            string? ran = null;
            string? unmeasured = null;
            await Task.Run(() => Ui.Post(() =>
            {
                var started = clock.ElapsedMilliseconds;
                unmeasured = BlockUntilMeasured(stall, 700);
                ran = $"from {started} to {clock.ElapsedMilliseconds} ms on thread {Environment.CurrentManagedThreadId} (the UI thread is {ui}, UI access {Dispatcher.UIThread.CheckAccess()})";
            }));
            var posted = clock.ElapsedMilliseconds;
            await PumpForAsync(TimeSpan.FromMilliseconds(100));
            Assert.True(ran is not null, $"The job didn't run (posted after {posted} ms).");
            Assert.Null(unmeasured);
            await PumpUntilRecordedAsync(stall);

            Assert.True(stall.MaxMilliseconds >= 400,
                $"The UI thread was blocked for 700 ms, but the monitor saw {stall.MaxMilliseconds:0} ms in {stall.Probes} probe(s). Posted after {posted} ms; the job ran {ran ?? "never"}.");
            Assert.StartsWith("the job posted at SweepStallMonitorTests.cs:", stall.JobOfMax);
        }
        finally
        {
            stall.Stop();
        }
    }

    [AvaloniaFact]
    public async Task A_stall_says_how_much_of_it_the_UI_thread_ran_and_how_busy_the_machine_was()
    {
        var stall = new SmokeTest.SweepStallMonitor();
        try
        {
            await PumpForAsync(TimeSpan.FromMilliseconds(200));
            stall.Reset();

            // The UI thread busy for 700 ms (layout, a command's own work): it ran on a core for most of the wait.
            Assert.Null(BlockUntilMeasured(stall, 700, spin: true));
            await PumpUntilRecordedAsync(stall);
            // macOS reads no page faults (Mach's thread_info and host_statistics give the rest, macOS CI run 46511221495).
            var faults = OperatingSystem.IsMacOS() ? string.Empty : @", \d+ (page fault\(s\) in the process|major page fault\(s\) on the UI thread)";
            var match = System.Text.RegularExpressions.Regex.Match(stall.CpuOfMax ?? string.Empty, @"^the UI thread ran (\d+) ms of it, the machine's cores were (\d+)% busy" + faults + "$");
            Assert.True(match.Success, $"The stall of {stall.MaxMilliseconds:0} ms said: {stall.CpuOfMax ?? "nothing"}.");
            var ran = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            var busy = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(ran >= 200 && ran <= stall.MaxMilliseconds + 50, $"The UI thread spun for 700 ms of a {stall.MaxMilliseconds:0} ms stall: {stall.CpuOfMax}.");
            Assert.InRange(busy, 0, 100);
        }
        finally
        {
            stall.Stop();
        }
    }

    [AvaloniaFact]
    public async Task A_stall_asleep_says_where_the_UI_thread_slept_and_what_every_thread_did()
    {
        var stall = new SmokeTest.SweepStallMonitor();
        try
        {
            await PumpForAsync(TimeSpan.FromMilliseconds(200));
            stall.Reset();

            // The UI thread asleep on a lock from the probe's first sample on, as in the WSL sweeps' stalls (ThreadStack),
            // until the monitor has sampled it four times: the third sample reads the stacks.
            using var release = new ManualResetEventSlim();
            var sampled = Task.Run(() =>
            {
                try
                {
                    if (!SpinWait.SpinUntil(() => stall.ProbePending, TimeSpan.FromSeconds(30)))
                    {
                        return "No probe of the monitor waited for the blocked UI thread in 30 s.";
                    }

                    var samples = stall.SamplesTaken;
                    return SpinWait.SpinUntil(() => stall.SamplesTaken >= samples + 4, TimeSpan.FromSeconds(30))
                        ? null
                        : $"The monitor took {stall.SamplesTaken - samples} sample(s) of the blocked UI thread in 30 s.";
                }
                finally
                {
                    release.Set();
                }
            });
            release.Wait(TimeSpan.FromSeconds(70));
            Assert.Null(await sampled);
            await PumpUntilRecordedAsync(stall);

            if (OperatingSystem.IsMacOS())
            {
                // Mach's run state: the UI thread waiting on the lock (S), as Linux's kernel says; no stack on macOS.
                Assert.Contains("; in the kernel S", stall.JobOfMax ?? $"nothing (a stall of {stall.MaxMilliseconds:0} ms)", StringComparison.Ordinal);
                Assert.Null(stall.StackOfMax);
                return;
            }

            if (!OperatingSystem.IsLinux())
            {
                Assert.Null(stall.StackOfMax); // read on Linux only
                return;
            }

            Assert.Matches(@"^system call \d+ at \S+; on its stack .*\.so[.\d]*\+0x[0-9a-f]+", stall.StackOfMax ?? $"nothing (a stall of {stall.MaxMilliseconds:0} ms: {stall.JobOfMax})");
            Assert.Contains(" in futex", stall.ThreadsOfMax ?? "nothing", StringComparison.Ordinal);
            Assert.Contains("; on its stack ", stall.ThreadsOfMax, StringComparison.Ordinal);
        }
        finally
        {
            stall.Stop();
        }
    }

    /// <summary>
    /// Blocks the UI thread (the caller) until a probe of the monitor waits for it and the monitor has sampled what it runs
    /// three times, then for <paramref name="milliseconds"/> more. A block of a fixed length isn't enough: the monitor
    /// probes every 20 ms and samples every 100 ms, but its thread can wake hundreds of milliseconds late on a loaded
    /// runner (macOS CI, job 122325528410: 2.7 s where the test takes 1.2 s), which could miss a block of 700 ms.
    /// </summary>
    /// <param name="spin">Busy the thread through the block instead of sleeping it (a stall in its own work).</param>
    /// <returns>Why the monitor didn't measure the block, or null (a posted job can't fail the test itself).</returns>
    private static string? BlockUntilMeasured(SmokeTest.SweepStallMonitor stall, int milliseconds, bool spin = false)
    {
        if (!SpinWait.SpinUntil(() => stall.ProbePending, TimeSpan.FromSeconds(30)))
        {
            return $"No probe of the monitor waited for the blocked UI thread in 30 s ({stall.Probes} answered since the reset).";
        }

        var samples = stall.SamplesTaken;
        if (!SpinWait.SpinUntil(() => stall.SamplesTaken >= samples + 3, TimeSpan.FromSeconds(30)))
        {
            return $"The monitor took {stall.SamplesTaken - samples} sample(s) of the blocked UI thread in 30 s.";
        }

        if (spin)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < milliseconds)
            {
                Thread.SpinWait(1000);
            }
        }
        else
        {
            Thread.Sleep(milliseconds);
        }

        return null;
    }

    /// <summary>
    /// Runs the dispatcher's jobs until the monitor has recorded every probe sent so far, the one that waited for the
    /// block among them (or 30 s). The probe is answered when the block ends, but the monitor's thread records its wait
    /// only when it next wakes, which can be hundreds of milliseconds later on a loaded runner: 300 ms of pumping after a
    /// 700 ms block read 0 ms on macOS CI (job 122325528410), and the monitor had recorded only the probe before it.
    /// </summary>
    private static async Task PumpUntilRecordedAsync(SmokeTest.SweepStallMonitor stall)
    {
        var sent = stall.ProbesSent;
        var clock = Stopwatch.StartNew();
        while (stall.ProbesRecorded < sent && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            await PumpForAsync(TimeSpan.FromMilliseconds(20));
        }
    }

    /// <summary>Runs the dispatcher's jobs for a while without blocking the UI thread between them (no pool timer needed).</summary>
    private static async Task PumpForAsync(TimeSpan duration)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration)
        {
            Dispatcher.UIThread.RunJobs();
            await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        }
    }
}

/// <summary>Tests that block the thread pool: alone, after the parallel ones.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PoolBlockingTests
{
    public const string Name = "Tests that block the thread pool";
}
