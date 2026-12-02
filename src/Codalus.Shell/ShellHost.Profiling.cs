using System.Globalization;
using Codalus.Diagnostics.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Build;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Diagnostics;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Profiling and diagnostics (M18a, ADR 0044 and 0045): the Performance Profiler (Alt+F2) that launches the startup
/// project or attaches to a running process with CPU Usage and .NET Counters and saves the session under
/// <c>.codalus/profiler/</c>; profiling reports; the Diagnostic Tools window, which follows the program being run or
/// debugged while it is open; the .NET Counters window. The work happens in <c>codalus-diaghost</c>.
/// </summary>
public sealed partial class ShellHost
{
    public const string ShowDiagnosticToolsSetting = "diagnostics.showDiagnosticToolsOnDebug";
    private const string ProfilerStatusItem = "codalus.profiler";

    private static readonly CounterProvider[] s_sessionCounters = [new(DiagnosticToolsViewModel.Runtime, CounterProviderKinds.EventCounters)];

    private ProfilingRun? _profiling;

    /// <summary>
    /// The program the collection in progress launched (null when it attached to a process or a compose service): it
    /// stops with the collection, and with the IDE (<see cref="StopProfiledProgramAsync"/>).
    /// </summary>
    private RunningProgram? _profiledProgram;
    private bool _reportsWired;

    public DiagnosticsService Profiling { get; private set; } = null!;

    public DiagnosticToolsViewModel DiagnosticTools { get; private set; } = null!;

    public CountersViewModel CountersWindow { get; private set; } = null!;

    /// <summary>The collection in progress, or null.</summary>
    public ProfilingRun? ActiveProfiling => _profiling;

    HotLineStore Editor.IEditorServices.HotLines => Profiling.HotLines;

    private void InitializeProfiling()
    {
        Profiling = new DiagnosticsService(DiagnosticsHostLaunch.Resolve);
        Profiling.Log += (_, line) => Workbench.Log.AppendLine("[diagnostics] " + line);
        DiagnosticTools = new DiagnosticToolsViewModel(Profiling, (pid, name) => StartProfilingAsync(new ProfilerRequest([ProfilerTools.Cpu], Launch: false, pid), name));
        CountersWindow = new CountersViewModel(Profiling, (title, name, filter, patterns) => Window?.SaveFileAsync(title, name, filter, patterns) ?? Task.FromResult<string?>(null));
        InitializeBenchmarks();
        Runs.RunningChanged += (_, _) => Ui.Post(FollowPrograms);
        Debugger.ProcessesChanged += (_, _) => Ui.Post(FollowPrograms);
        Debugger.StateChanged += (_, _) => Ui.Post(() =>
        {
            if (Debugger.IsActive && Workbench.Settings.GetBoolean(ShowDiagnosticToolsSetting, false) && Layout is not null && !Layout.IsVisible(DiagnosticToolsViewModel.ToolWindowId))
            {
                Layout.ShowToolWindow(DiagnosticToolsViewModel.ToolWindowId, focus: false);
                FollowPrograms();
            }
        });
    }

    /// <summary>The solution's sessions folder (the state folder's without a solution).</summary>
    public string ProfilerSessionsRoot
    {
        get
        {
            var folder = Solutions.Solution?.Path is { } path ? (Directory.Exists(path) ? path : Path.GetDirectoryName(path)) : null;
            return ProfilerSessionStore.Root(folder, Paths.State);
        }
    }

    // ------------------------------------------------------------------ the Diagnostic Tools window

    public void ShowDiagnosticTools()
    {
        Layout.ShowToolWindow(DiagnosticToolsViewModel.ToolWindowId, focus: true);
        FollowPrograms();
    }

    public void ShowCounters()
    {
        Layout.ShowToolWindow(CountersViewModel.ToolWindowId, focus: true);
        if (CountersWindow.Processes.Count == 0)
        {
            _ = CountersWindow.RefreshAsync();
        }
    }

    /// <summary>
    /// While the Diagnostic Tools window is open, it follows the newest local program: the debugged one first, else the
    /// newest one run without debugging (not one under <c>dotnet watch</c>, whose process is the watcher).
    /// </summary>
    private void FollowPrograms()
    {
        if (Layout is null || !Layout.IsVisible(DiagnosticToolsViewModel.ToolWindowId))
        {
            return;
        }

        var debugged = Debugger.IsActive ? Debugger.Processes.LastOrDefault(p => p is { Id: not null, Ended: false, Target: null }) : null;
        if (debugged is { Id: { } id })
        {
            _ = DiagnosticTools.AttachAsync(id, debugged.Name);
            return;
        }

        if (Runs.Running.LastOrDefault(p => !p.HasExited && p.HotReload is null) is { } program)
        {
            _ = DiagnosticTools.AttachAsync(program.ProcessId, program.Name);
        }
    }

    // ------------------------------------------------------------------ the Performance Profiler

    /// <summary>Opens the Performance Profiler (Alt+F2).</summary>
    public PerformanceProfilerViewModel OpenProfiler() =>
        OpenManagement("profiler", () => new PerformanceProfilerViewModel(new ProfilerHost(this)), _ => Localizer.Get("msg.profiling.performanceProfilerTitle", "Performance Profiler"));

    /// <summary>The Performance Profiler's view of the shell.</summary>
    private sealed class ProfilerHost(ShellHost shell) : IProfilerHost
    {
        public string? StartupProjectName => shell.Runs.StartupProject is { } project ? Path.GetFileNameWithoutExtension(project) : null;

        public ProfilingRun? Active => shell._profiling;

        public Task<IReadOnlyList<DotnetProcess>> ProcessesAsync(CancellationToken cancellationToken) => shell.Profiling.ProcessesAsync(cancellationToken);

        public IReadOnlyList<string> ComposeServices() => [.. shell.ComposeProfileTargets().Select(t => t.Service)];

        public Task<ProfilingRun?> StartAsync(ProfilerRequest request) => shell.StartProfilingAsync(request);

        public IReadOnlyList<ProfilerSession> Sessions() => ProfilerSessionStore.List(shell.ProfilerSessionsRoot);

        public void OpenSession(ProfilerSession session) => shell.OpenProfilingReport(session);

        public void CompareSessions(ProfilerSession baseline, ProfilerSession session) => shell.OpenProfilingComparison(baseline, session);

        public void DeleteSession(ProfilerSession session)
        {
            try
            {
                ProfilerSessionStore.Delete(session);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                shell.Workbench.Notifications.Error(Localizer.Format("msg.profiling.couldNotBeDeleted", "{0} could not be deleted: {1}", session.Name, ex.Message));
            }
        }
    }

    /// <summary>
    /// Starts collecting: the startup project built and launched held before <c>Main</c> (so its startup is profiled
    /// too), a running process, or (M63b) a compose service fast mode runs, attached through its diagnostic port. The
    /// trace and the counters go to a new session folder; stopping (or the process exiting) saves the session and opens
    /// its report.
    /// </summary>
    /// <param name="request">The tools, and whether to launch or which process.</param>
    /// <param name="processName">The name of the process attached to, for the session.</param>
    /// <param name="launchProject">The project to launch (an agent's profile_start, M60); the startup project by default.</param>
    public async Task<ProfilingRun?> StartProfilingAsync(ProfilerRequest request, string? processName = null, string? launchProject = null)
    {
        if (_profiling is not null)
        {
            Workbench.Notifications.Warning(Localizer.Get("msg.profiling.aProfilingSessionIsAlreadyCollecting", "A profiling session is already collecting: stop it first."));
            return null;
        }

        if (!Profiling.IsAvailable)
        {
            Workbench.Notifications.Error(Localizer.Get("msg.profiling.theDiagnosticsHostCodalusDiaghostWas", "The diagnostics host (codalus-diaghost) was not found."));
            return null;
        }

        RunningProgram? program = null;
        string target;
        string? project = null;
        int processId;
        DiagnosticsTarget? port = null;
        if (request.ComposeService is { } service)
        {
            if (ComposeProfileTarget(service) is not { } socket)
            {
                return null; // said why
            }

            port = DiagnosticsTarget.Socket(socket);
            processId = 0;
            target = service;
        }
        else if (request.Launch)
        {
            project = launchProject ?? Runs.StartupProject;
            if (project is null || !RequireTrustedSolution(Localizer.Get("msg.profiling.profilingTheStartupProjectFeature", "Profiling the startup project")))
            {
                if (project is null)
                {
                    Workbench.Notifications.Warning(Localizer.Get("msg.profiling.thereIsNoStartupProjectTo", "There is no startup project to profile."));
                }

                return null;
            }

            if (WarnIfWindowsOnly(project))
            {
                return null; // a WinForms or WPF app off Windows (M40a)
            }

            if (!await BuildBeforeRunAsync(project).ConfigureAwait(true))
            {
                StatusBar.ShowMessage(Localizer.Get("msg.profiling.theBuildFailedSoNothingWas", "The build failed, so nothing was profiled."), TimeSpan.FromSeconds(6));
                return null;
            }

            try
            {
                var (plan, _, _) = await Runs.LaunchPlanAsync(project, CancellationToken.None).ConfigureAwait(true);
                var environment = new Dictionary<string, string>(plan.Environment, StringComparer.Ordinal) { [ProfilingLaunch.SuspendVariable] = "1" };
                target = Path.GetFileNameWithoutExtension(project);
                program = Runs.StartPlan(project, target, plan with { Environment = environment });
                processId = program.ProcessId;
                if (program.Channel is { } channel)
                {
                    Workbench.Output.Show(channel);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException)
            {
                Workbench.Notifications.Error(Localizer.Format("msg.profiling.couldNotStart", "Could not start {0}: {1}", Path.GetFileNameWithoutExtension(project), ex.Message));
                return null;
            }
        }
        else if (request.ProcessId is { } pid)
        {
            processId = pid;
            target = processName ?? "process";
        }
        else
        {
            return null;
        }

        var startedAt = DateTimeOffset.Now;
        var folder = ProfilerSessionStore.CreateFolder(ProfilerSessionsRoot, target, startedAt);
        var diagnosticsTarget = port ?? DiagnosticsTarget.Process(processId);
        var named = request.Launch || port is not null; // its name is known: the project's, or the service's
        TraceRecordingHandle? trace = null;
        CounterMonitor? counters = null;
        var traced = request.Tools.Where(ProfilerTools.Traced.Contains).ToList();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            if (traced.Count > 0)
            {
                trace = await Profiling.StartTraceAsync(diagnosticsTarget, Path.Combine(folder, "trace.nettrace"), traced, null, timeout.Token).ConfigureAwait(true);
                target = named ? target : trace.ProcessName;
            }

            if (request.Has(ProfilerTools.Counters))
            {
                counters = await Profiling.StartCountersAsync(diagnosticsTarget, s_sessionCounters, 1, runtimeEvents: true, timeout.Token).ConfigureAwait(true);
                target = named ? target : counters.ProcessName;
            }

            if (request.Launch)
            {
                await Profiling.ResumeAsync(processId, timeout.Token).ConfigureAwait(true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException)
        {
            var reason = ex is OperationCanceledException && timeout.IsCancellationRequested
                ? Localizer.Get("msg.profiling.theDiagnosticsHostDidNotAnswer", "the diagnostics host didn't answer within 60 s.")
                : ex.Message;
            Workbench.Notifications.Error(Localizer.Format("msg.profiling.profilingCouldNotStart", "Profiling {0} could not start: {1}", target, reason));
            program?.Stop();
            if (trace is not null)
            {
                await StopQuietlyAsync(trace).ConfigureAwait(true);
            }

            if (counters is not null)
            {
                await counters.StopAsync(CancellationToken.None).ConfigureAwait(true);
            }

            TryDeleteFolder(folder);
            return null;
        }

        List<string> tools = [.. request.Tools.Where(t => (ProfilerTools.Traced.Contains(t) && trace is not null) || (t == ProfilerTools.Counters && counters is not null) || t == ProfilerTools.Memory)];
        var name = target;
        var memory = request.Has(ProfilerTools.Memory);
        ProfilingRun? created = null;
        var run = new ProfilingRun(target, processId, tools, async r =>
        {
            var session = await FinishProfilingAsync(r, folder, name, project, startedAt, trace, counters, program, port is not null).ConfigureAwait(true);
            if (_profiling == r)
            {
                _profiling = null;
                Interlocked.CompareExchange(ref _profiledProgram, null, program);
                Workbench.Context.Set("profilerCollecting", false);
            }

            return session;
        })
        {
            TakeSnapshot = memory ? () => TakeSnapshotAsync(created!, diagnosticsTarget, folder) : null,

            // A dump is written by the debug companion here, of a process of this machine: not of a container's.
            CreateDump = memory && port is null ? () => CreateProfilingDumpAsync(created!, folder) : null,
            ComposeService = request.ComposeService,
        };
        created = run;
        _profiling = run;
        _profiledProgram = program;
        Workbench.Context.Set("profilerCollecting", true);
        if (port is not null)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.profiling.attachedToComposeService", "Profiling the compose service {0}, attached while it runs: its start-up isn't in the profile.", target), TimeSpan.FromSeconds(8));
        }

        Workbench.StatusBar.Set(new StatusBarItem(ProfilerStatusItem, Localizer.Format("msg.profiling.statusProfiling", "$(record) Profiling {0}", target), StatusBarAlignment.Left, 40, ContributionSource.Shell.Id)
        {
            Command = "profiler.stop",
            Tooltip = Localizer.Get("msg.profiling.statusTooltip", "Collecting a profile: click to stop and see the report."),
            AccessibleName = Localizer.Format("msg.profiling.statusAccessibleName", "Profiling {0}: stop collection", target),
        });

        // The process ending stops the collection by itself; not once the IDE is closing, which abandons it (and stops
        // the program it launched: DisposeProfilingAsync).
        void Exited() => Ui.Post(() =>
        {
            if (!_disposeStarted)
            {
                _ = run.StopAsync();
            }
        });
        if (trace is not null)
        {
            trace.ProcessExited += (_, _) => Exited();
        }
        else if (counters is not null)
        {
            counters.Stopped += (_, _) => Exited();
        }
        else if (program is not null)
        {
            _ = program.Exited.ContinueWith(_ => Exited(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        return run;
    }

    /// <summary>Memory Usage: a heap snapshot of the program being profiled, into the session folder.</summary>
    private async Task<string?> TakeSnapshotAsync(ProfilingRun run, DiagnosticsTarget target, string folder)
    {
        var file = string.Create(CultureInfo.InvariantCulture, $"heap-{run.Snapshots.Count + 1}.nettrace");
        try
        {
            StatusBar.ShowMessage(Localizer.Get("msg.profiling.takingAHeapSnapshot", "Taking a heap snapshot…"), TimeSpan.FromSeconds(5));
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            await Profiling.TakeHeapSnapshotAsync(target, Path.Combine(folder, file), timeout.Token).ConfigureAwait(true);
            run.Snapshots.Add(file);
            return file;
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.profiling.theHeapSnapshotCouldNotBe", "The heap snapshot could not be taken: {0}", ex.Message));
            return null;
        }
    }

    /// <summary>
    /// How long the profiler's full dump may take: longer than the debug companion host's own limit (3 minutes), whose
    /// failure says how far the dump got (tests: shorter).
    /// </summary>
    internal TimeSpan ProfilingDumpTimeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Tests: writes the profiler's full dump (process, path) in place of the debug companion host.</summary>
    internal Func<int, string, CancellationToken, Task>? WriteProfilingDump { get; set; }

    /// <summary>
    /// Memory Usage: a full dump of the program being profiled (the debug companion host writes it), into the session
    /// folder. A failure says why, in the notification and the Performance Profiler's status
    /// (<see cref="ProfilingRun.DumpError"/>): a dump that doesn't come as the debugger's Create Dump says it
    /// (<see cref="Codalus.Debugging.Companion.DumpAdvice"/>), with macOS' password prompt, which holds every dump until it's answered.
    /// </summary>
    private async Task<string?> CreateProfilingDumpAsync(ProfilingRun run, string folder)
    {
        const string File = "full.dmp";
        string reason;
        using var timeout = new CancellationTokenSource(ProfilingDumpTimeout);
        try
        {
            StatusBar.ShowMessage(Localizer.Get("msg.profiling.writingAFullDump", "Writing a full dump…"), TimeSpan.FromSeconds(10));
            var path = Path.Combine(folder, File);
            await (WriteProfilingDump is { } write
                ? write(run.ProcessId, path, timeout.Token)
                : Companion.CreateDumpAsync(run.ProcessId, path, "full", timeout.Token)).ConfigureAwait(true);
            run.Dump = File;
            run.DumpError = null;
            return File;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The wait ran out (a cancellation, or the host's "Request cancelled."): the host never said why.
            reason = timeout.IsCancellationRequested ? Codalus.Debugging.Companion.DumpAdvice.NotWrittenWithin(ProfilingDumpTimeout) : ex.Message;
        }

        run.DumpError = reason;
        Workbench.Log.AppendLine("[profiler] The full dump could not be written: " + reason);
        Workbench.Notifications.Error(Localizer.Format("msg.profiling.theDumpCouldNotBeWritten", "The dump could not be written: {0}", reason));
        return null;
    }

    private static async Task StopQuietlyAsync(TraceRecordingHandle trace)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await trace.StopAsync(timeout.Token).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException)
        {
        }
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Stops the tools, saves the session, and opens its report; null when nothing could be saved.</summary>
    private async Task<ProfilerSession?> FinishProfilingAsync(ProfilingRun run, string folder, string name, string? project, DateTimeOffset startedAt, TraceRecordingHandle? trace, CounterMonitor? counters, RunningProgram? program, bool service)
    {
        Workbench.StatusBar.Remove(ProfilerStatusItem);
        StatusBar.ShowMessage(Localizer.Format("msg.profiling.stoppingTheProfilingOf", "Stopping the profiling of {0}…", name), TimeSpan.FromSeconds(4));
        string? traceFile = null;
        string? countersFile = null;
        if (trace is not null)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                var stopped = await trace.StopAsync(timeout.Token).ConfigureAwait(true);
                traceFile = stopped.Bytes > 0 ? Path.GetFileName(stopped.Path) : null;
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException)
            {
                Workbench.Notifications.Error(Localizer.Format("msg.profiling.theCpuTraceOfCouldNot", "The CPU trace of {0} could not be finished: {1}", name, ex.Message));
            }
        }

        if (counters is not null)
        {
            if (counters.IsRunning)
            {
                await counters.StopAsync(CancellationToken.None).ConfigureAwait(true);
            }

            try
            {
                await File.WriteAllTextAsync(Path.Combine(folder, "counters.json"), CounterExport.ToJson(counters)).ConfigureAwait(true);
                countersFile = "counters.json";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Workbench.Notifications.Error(Localizer.Format("msg.profiling.theCountersOfCouldNotBe", "The counters of {0} could not be saved: {1}", name, ex.Message));
            }
        }

        // A program launched to be profiled stops with the collection.
        _ = StopProfiledProgramAsync(program);

        if (traceFile is null && countersFile is null && run.Snapshots.Count == 0 && run.Dump is null)
        {
            TryDeleteFolder(folder);
            return null;
        }

        var session = new ProfilerSession(
            string.Create(CultureInfo.CurrentCulture, $"{name} {startedAt.LocalDateTime:yyyy-MM-dd HH:mm:ss}"),
            startedAt,
            (DateTimeOffset.Now - startedAt).TotalSeconds,
            service ? ProfilerSession.ServiceTarget : project is null ? ProfilerSession.ProcessTarget : ProfilerSession.LaunchTarget,
            project,
            name,
            run.ProcessId,
            run.Tools,
            traceFile,
            countersFile,
            run.Snapshots.Count == 0 ? null : [.. run.Snapshots],
            run.Dump)
        { Folder = folder };
        try
        {
            ProfilerSessionStore.Save(session);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.profiling.theProfilingSessionCouldNotBe", "The profiling session could not be saved: {0}", ex.Message));
            return null;
        }

        OpenProfilingReport(session);
        return session;
    }

    /// <summary>Stops the collection in progress (the status bar item, Debug → Stop Collection).</summary>
    public Task StopProfilingAsync() => _profiling?.StopAsync() ?? Task.FromResult<ProfilerSession?>(null);

    // ------------------------------------------------------------------ reports

    /// <summary>Opens a session's report (once per session).</summary>
    public ProfilingReportViewModel OpenProfilingReport(ProfilerSession session)
    {
        WireReports();
        return OpenManagement(
            "profilerReport:" + session.Folder,
            () => new ProfilingReportViewModel(Profiling, session, OpenSourceLineAsync)
            {
                SaveFile = (title, name, filter, patterns) => Window?.SaveFileAsync(title, name, filter, patterns) ?? Task.FromResult<string?>(null),
                OpenDump = path => OpenDumpAsync(path),
                SummarizeWithAi = SummarizeProfileWithAiAsync,
            },
            vm => Localizer.Format("msg.profiling.reportTitle", "Report: {0}", vm.Session.ProcessName));
    }

    /// <summary>Reports and comparisons close their traces in the host when their documents close.</summary>
    private void WireReports()
    {
        if (!_reportsWired)
        {
            _reportsWired = true;
            Layout.DocumentClosed += (_, document) =>
            {
                if (document is SolutionManagementDocument { ViewModel: ProfilingReportViewModel or ProfilingComparisonViewModel } closed)
                {
                    _ = ((IAsyncDisposable)closed.ViewModel).DisposeAsync().AsTask();
                }
            };
        }
    }

    /// <summary>Opens a saved session (its folder's session.json) or a <c>.nettrace</c> file someone recorded.</summary>
    public async Task OpenProfilingFileAsync(string? path = null)
    {
        path ??= Window is null ? null : await Window.PickFileAsync(Localizer.Get("msg.profiling.openProfilingSession", "Open Profiling Session"), Localizer.Get("msg.profiling.sessionsAndTraces", "Profiling sessions and traces"), ["session.json", "*.nettrace"]).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        if (ProfilerSessionStore.Load(path) is { } session)
        {
            OpenProfilingReport(session);
            return;
        }

        if (path.EndsWith(".nettrace", StringComparison.OrdinalIgnoreCase) && File.Exists(path))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            OpenProfilingReport(new ProfilerSession(Path.GetFileName(path), File.GetLastWriteTime(path), 0, ProfilerSession.ProcessTarget, null, name, 0, [ProfilerTools.Cpu], Path.GetFileName(path), null)
            {
                Folder = Path.GetDirectoryName(Path.GetFullPath(path))!,
            });
            return;
        }

        Workbench.Notifications.Warning(Localizer.Format("msg.profiling.isNotAProfilingSessionOr", "{0} is not a profiling session or a .nettrace file.", Path.GetFileName(path)));
    }

    /// <summary>Opens a comparison of two saved sessions (CPU functions and, with snapshots, the heap's growth).</summary>
    public ProfilingComparisonViewModel OpenProfilingComparison(ProfilerSession baseline, ProfilerSession session)
    {
        WireReports();
        return OpenManagement(
            "profilerCompare:" + baseline.Folder + "|" + session.Folder,
            () => new ProfilingComparisonViewModel(Profiling, baseline, session),
            vm => Localizer.Format("msg.profiling.compareTitle", "Compare: {0}", vm.Session.ProcessName));
    }

    /// <summary>
    /// A program launched to be profiled ends, with every process it started (<see cref="RunningProgram.StopAsync"/>,
    /// <c>ProcessTree.Kill</c>): at the end of its collection, and when the IDE closes during it.
    /// </summary>
    private static Task StopProfiledProgramAsync(RunningProgram? program) =>
        program is { HasExited: false } ? program.StopAsync() : Task.CompletedTask;

    /// <summary>
    /// On exit: a collection in progress is abandoned (its folder keeps what was written), and the program it launched
    /// stops as Stop Collection stops it: left running, it outlived the IDE (re-parented to launchd or init). A program
    /// run with Run or Ctrl+F5 isn't one of these.
    /// </summary>
    private async Task DisposeProfilingAsync()
    {
        var program = StopProfiledProgramAsync(Interlocked.Exchange(ref _profiledProgram, null));
        DiagnosticTools.Dispose();
        CountersWindow.Dispose();
        await Profiling.DisposeAsync().ConfigureAwait(false);
        await program.ConfigureAwait(false);
    }
}
