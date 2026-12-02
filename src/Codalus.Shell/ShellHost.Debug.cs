using System.Globalization;
using Codalus.Debugging;
using Codalus.LanguageServices.Protocol;
using Codalus.Platform;
using Codalus.Projects.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Build;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.FileSystem;
using Codalus.Workbench.Output;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>Debugging (ADR 0007): sessions on netcoredbg, breakpoints, stepping and the debugger's tool windows.</summary>
public sealed partial class ShellHost
{
    public const string JustMyCodeSetting = "debug.justMyCode";

    /// <summary>Step over properties and operators (M14b).</summary>
    public const string StepFilteringSetting = "debug.stepOverPropertiesAndOperators";

    /// <summary>With several startup projects, a stop in one program pauses the others (M58); on by default.</summary>
    public const string BreakAllProcessesSetting = "debug.breakAllProcesses";

    /// <summary>The adapter that debugs .NET programs: netcoredbg, or Codalus IDE's own, a preview (M54, ADR 0086).</summary>
    public const string DebugAdapterSetting = "debug.adapter";

    private const string DebugStatusItem = "codalus.debug";
    private bool _debugWindowsShown;
    private string? _pendingBrowserUrl;

    public DebugService Debugger { get; private set; } = null!;

    public VariablesViewModel Locals { get; private set; } = null!;

    public VariablesViewModel Autos { get; private set; } = null!;

    public WatchViewModel Watch { get; private set; } = null!;

    public CallStackViewModel CallStack { get; private set; } = null!;

    public DebugConsoleViewModel DebugConsole { get; private set; } = null!;

    public BreakpointsViewModel BreakpointList { get; private set; } = null!;

    DebugService Editor.IEditorServices.Debugger => Debugger;

    public OutputChannel DebugLog => Workbench.Output.GetOrCreate("codalus.debug", "Debug");

    /// <summary>The Debug Console's views of each program of a session of several (#648), over <see cref="DebugLog"/>.</summary>
    public DebugConsoleChannels DebugConsoleChannels => _debugConsoleChannels ??= new DebugConsoleChannels(DebugLog);

    private DebugConsoleChannels? _debugConsoleChannels;

    /// <summary>The folder of the debug sessions' logs: <c>debugger</c> under the logs folder.</summary>
    public string DebugSessionsFolder => Path.Combine(Paths.Logs, "debugger");

    /// <summary>Each debug session's debugger messages, on disk (<see cref="DebugSessionLog"/>).</summary>
    public DebugSessionLog DebugSessions { get; private set; } = null!;

    private void InitializeDebugging()
    {
        Debugger = new DebugService(DebugAdapterLocator.Resolve)
        {
            JustMyCode = Workbench.Settings.GetBoolean(JustMyCodeSetting, true),
            AdapterSetting = () => Workbench.Settings.GetString(DebugAdapterSetting, DebugService.CodalusAdapter),
        };
        // [DebuggerDisplay] and [DebuggerBrowsable] from the companion host (M14b); netcoredbg doesn't apply them.
        // A remote session's modules are read where they are, by the companion in the debugger's bundle there (M58b).
        Debugger.Displays = new DebuggerDisplays(async (type, modules, cancellationToken) =>
            (_remoteCompanion is { } remote ? await RemoteTypeDisplayAsync(remote, type, modules, cancellationToken).ConfigureAwait(false) : null)
            ?? await Companion.TypeDisplayAsync(type, modules, cancellationToken).ConfigureAwait(false));
        Debugger.Ended += (_, _) => UseRemoteCompanion(null);
        // Each session's debugger messages on disk, the last few kept, for Report a Problem (DebugSessionLog).
        DebugSessions = new DebugSessionLog(DebugSessionsFolder);
        DebugSessions.Follow(Debugger);
        // The solution's own code (D44): a module named as one of its projects, or built under one's folder.
        Debugger.IsUserModule = path => path is not null && Solutions.Projects.Values.Any(p =>
            string.Equals(p.Name, Path.GetFileNameWithoutExtension(path), StringComparison.OrdinalIgnoreCase)
            || (Path.GetDirectoryName(p.Path) is { Length: > 0 } folder && path.StartsWith(folder + Path.DirectorySeparatorChar, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)));
        // Each module's answer is kept for the session (M56), until the projects it was told from change.
        Solutions.SolutionChanged += (_, _) => Debugger.UserCodeChanged();
        Solutions.ProjectChanged += (_, _) => Debugger.UserCodeChanged();
        Locals = new VariablesViewModel(Debugger, autos: false, LineText);
        Autos = new VariablesViewModel(Debugger, autos: true, LineText);
        Watch = new WatchViewModel(Debugger);
        CallStack = new CallStackViewModel(Debugger, (path, line) => OpenFileAsync(path, preview: false, new Position(Math.Max(0, line - 1), 0)));
        DebugConsole = new DebugConsoleViewModel(Debugger, DebugConsoleChannels, EditorFont);
        BreakpointList = new BreakpointsViewModel(Debugger, (path, line) => OpenFileAsync(path, preview: false, new Position(Math.Max(0, line - 1), 0)));
        VariableActions.AddWatch = expression => AddWatchAsync(expression);
        VariableActions.QuickWatch = expression => ShowQuickWatchAsync(expression);
        VariableActions.Visualize = VisualizeAsync;
        VariableActions.PluginVisualizers = type => [.. Plugins.DebugVisualizers.For(type).Select(v => (v.Id, v.Title))];
        VariableActions.VisualizeWithPlugin = VisualizeWithPluginAsync;
        VariableActions.AskAi = AskAiAboutValueAsync;
        VariableActions.CanAskAi = () => Ai.IsEnabled;
        VariableActions.MakeObjectId = expression => MakeObjectIdAsync(expression);
        VariableActions.CanMakeObjectId = () => Debugger.CanMakeObjectIds;
        VariableActions.DeleteObjectId = DeleteObjectIdAsync;
        VariableActions.CopyText = async text =>
        {
            if (Window?.Clipboard is { } clipboard)
            {
                await Codalus.Shell.Infrastructure.SafeClipboard.TrySetTextAsync(clipboard, text).ConfigureAwait(true);
            }
        };

        Debugger.StateChanged += (_, _) => Ui.Post(OnDebugStateChanged);
        Debugger.Stopped += (_, stop) => Ui.Post(() => _ = OnDebugStoppedAsync(stop));
        Debugger.Output += (_, output) => OnDebugOutput(output);
        Debugger.Ended += (_, code) => Ui.Post(() => StatusBar.ShowMessage(
            code is { } c ? Localizer.Format("msg.debug.theProgramExitedWithCode", "The program exited with code {0}.", c.ToString(CultureInfo.InvariantCulture)) : Localizer.Get("msg.debug.debuggingStopped", "Debugging stopped."), TimeSpan.FromSeconds(6)));
        Debugger.Breakpoints.Changed += (_, _) => Ui.Post(() => Workbench.Context.Set("hasBreakpoints", Debugger.Breakpoints.All.Count + Debugger.Breakpoints.Functions.Count > 0));
        Watch.Changed += (_, _) => SaveEditorSession();
        Debugger.ProcessesChanged += (_, _) => Ui.Post(() =>
        {
            Workbench.Context.Set("debugCanDetach", Debugger.CanDetach);
            Workbench.Context.Set("debugCanAddProgram", Debugger.CanAddLaunch); // #547: Attach to Process adds to it
        });
        InitializeDebugDepth();
        InitializeLiveTree();
        InitializeDebugSessions();
        OnDebugStateChanged();
    }

    private string? LineText(string path, int line)
    {
        if (Editors.FirstOrDefault(e => SolutionPaths.Comparer.Equals(e.Model.Path, path)) is { } editor)
        {
            var text = editor.Model.Text;
            return line >= 1 && line <= text.LineCount ? text.GetText(text.GetLineByNumber(line)) : null;
        }

        return null;
    }

    /// <summary>
    /// Each debugged program's stdout since its last line break (by <see cref="DebugOutput.Program"/>, "" in a session
    /// of one): the debugger sends output in any chunks, and two programs' halves of lines mustn't make one.
    /// </summary>
    private readonly Dictionary<string, System.Text.StringBuilder> _stdoutLine = new(StringComparer.Ordinal);

    private void OnDebugOutput(DebugOutput output)
    {
        // The program's standard error shows in the error color (M34h); a session of several programs gives each its
        // view and prefixes its lines (#648).
        DebugConsoleChannels.Write(output);

        if (output.Category != "stdout")
        {
            return;
        }

        // Markers are looked for in whole lines: "Now listening on:" can arrive split across two output events.
        List<string> lines = [];
        lock (_stdoutLine)
        {
            var key = output.Program ?? string.Empty;
            if (!_stdoutLine.TryGetValue(key, out var line))
            {
                _stdoutLine[key] = line = new System.Text.StringBuilder();
            }

            line.Append(output.Text);
            var text = line.ToString();
            var end = text.LastIndexOf('\n');
            if (end >= 0)
            {
                lines.AddRange(text[..end].Split('\n'));
                line.Remove(0, end + 1);
            }
        }

        foreach (var line in lines)
        {
            OnDebuggedLine(output with { Text = line });
        }
    }

    private void OnDebuggedLine(DebugOutput output)
    {
        OnServerOutput(output);
        if (output.Text.Contains("Now listening on:", StringComparison.Ordinal) || output.Text.Contains("Application started.", StringComparison.Ordinal))
        {
            // One page per server that starts listening (several with multiple startup projects, M14c).
            var url = Interlocked.Exchange(ref _pendingBrowserUrl, null);
            if (url is null)
            {
                Ui.Post(() =>
                {
                    if (_pendingBrowserUrls.TryDequeue(out var next) && Uri.TryCreate(next, UriKind.Absolute, out var nextUri))
                    {
                        TryOpenExternalUrl(nextUri);
                    }
                });
            }
            else if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                TryOpenExternalUrl(uri);
            }
        }
    }

    /// <summary>
    /// A server whose output the Debug Console doesn't show (a console window of its own), or that never logs "Now
    /// listening on", still gets its browser: once the launch profile's address accepts connections.
    /// </summary>
    private void OpenBrowserLater()
    {
        if (Volatile.Read(ref _pendingBrowserUrl) is not { } pending || !Uri.TryCreate(pending, UriKind.Absolute, out var address))
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            if (await ServerProbe.WaitUntilListeningAsync(address, TimeSpan.FromMinutes(2), () => Debugger.State != DebugState.Idle && Volatile.Read(ref _pendingBrowserUrl) is not null, CancellationToken.None).ConfigureAwait(false)
                && Interlocked.Exchange(ref _pendingBrowserUrl, null) is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                Ui.Post(() => TryOpenExternalUrl(uri));
            }
        });
    }

    // ------------------------------------------------------------------ start and stop

    /// <summary>F5: continues a stopped program, or builds the startup project and starts it under the debugger.</summary>
    public async Task StartDebuggingAsync(string? argument = null)
    {
        if (Debugger.State == DebugState.Stopped)
        {
            await Debugger.ContinueAsync().ConfigureAwait(true);
            return;
        }

        if (Debugger.IsActive)
        {
            return;
        }

        if (WatchedServerDebugSession is { IsFollowing: true })
        {
            // Between two servers of a Blazor Web App that dotnet watch restarted (#75): the session comes back by itself.
            StatusBar.ShowMessage(Localizer.Get("msg.debug.followingTheRestart", "Debugging goes on once the app has restarted…"), TimeSpan.FromSeconds(4));
            return;
        }

        if (BeginLaunch(argument, debug: true) is not { } launch)
        {
            return;
        }

        using (launch)
        {
            await StartDebuggingAsync(argument, launch).ConfigureAwait(true);
        }
    }

    /// <summary>F5 from the start: the build, then the debug session; Stop meanwhile cancels it (<paramref name="launch"/>).</summary>
    private async Task StartDebuggingAsync(string? argument, Launch launch)
    {
        _debugLaunchUrl = null;
        if (argument is null && await StartFolderLaunchAsync(debug: true).ConfigureAwait(true))
        {
            return; // a folder's launch configuration (ADR 0033)
        }

        if (argument is null && Runs.MultipleStartup)
        {
            await StartStartupProjectsAsync(debug: true).ConfigureAwait(true);
            return;
        }

        var project = argument is not null ? Path.GetFullPath(argument) : Runs.StartupProject;
        if (project is null && ActiveEditor?.Model.Path is { } htmlFile && IsHtmlFile(htmlFile) && File.Exists(htmlFile))
        {
            // Nothing to build: a page debugs in the browser (ADR 0027).
            await DebugWebPageAsync(htmlFile).ConfigureAwait(true);
            return;
        }

        if (project is null)
        {
            Workbench.Notifications.Warning(Solutions.IsOpen
                ? Localizer.Get("msg.debug.thereIsNoStartupProject", "There is no startup project: the solution has no executable project. Set one with 'Set as Startup Project'.")
                : Localizer.Get("msg.debug.openASolutionToDebugIt", "Open a solution to debug it."));
            return;
        }

        if (Remote is null && IsMobileProject(project))
        {
            // A .NET MAUI or mobile app (M20a): it runs on its device; the Mono debugger comes later (TODO(issue): M20b).
            await StartOnDeviceAsync(project, debug: true).ConfigureAwait(true);
            return;
        }

        if (WarnIfWindowsOnly(project))
        {
            return; // a WinForms, WPF, WinUI or .NET Framework app off Windows (M40a, M44, M43a)
        }

        if (await TryStartPackagedAppAsync(project, debug: true).ConfigureAwait(true))
        {
            return; // a packaged WinUI 3 app (M44): started by Windows, then netcoredbg attaches
        }

        if (!await BuildBeforeRunAsync(project).ConfigureAwait(true) || launch.IsCanceled)
        {
            if (!launch.IsCanceled && Builds.LastBuild is { Result: { Canceled: false, Errors: > 0 } })
            {
                StatusBar.ShowMessage(Localizer.Get("msg.debug.theBuildFailedSoDebuggingDid", "The build failed, so debugging did not start."), TimeSpan.FromSeconds(6));
            }

            return;
        }

        DevCertificateCheck = OfferDevCertificateAsync(project);
        try
        {
            var (info, profiles, error) = await Runs.GetProfilesAsync(project, CancellationToken.None).ConfigureAwait(true);
            var profile = Runs.ResolveProfile(project, profiles);
            if (Remote is { } remote)
            {
                // A remote window (M21): netcoredbg runs there, through the server.
                ClearDebugLogForNewSession();
                await StartRemoteAsync(remote, project, info, profile, debug: true).ConfigureAwait(true);
                return;
            }

            if (IsAspireHost(project))
            {
                // An Aspire AppHost debugs its projects in its session (ADR 0043).
                await StartAspireAsync(project, debug: true).ConfigureAwait(true);
                return;
            }

            if (IsContainerProfile(profile))
            {
                // The "Container (Dockerfile)" profile (ADR 0042).
                await StartInContainerAsync(project, info, profile!, debug: true).ConfigureAwait(true);
                return;
            }

            var plan = await Runs.LaunchPlanAsync(info, profile, CancellationToken.None).ConfigureAwait(true);
            _debugLaunchUrl = WebAppUrl(plan); // a web app is expected to listen there (the agent's tools wait for it)
            ClearDebugLogForNewSession();
            if (error is not null)
            {
                DebugLog.AppendLine("Ignoring the launch settings: " + error);
            }

            if (plan.Wsl is null && LaunchPlanner.BrowserDebugTarget(info, profile) is { } target)
            {
                // A Blazor WebAssembly app runs in the browser: debug it there (ADR 0026).
                Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
                await StartBrowserDebuggingAsync(project, target).ConfigureAwait(true);
                return;
            }

            DebugLog.AppendLine($"> {plan.FileName} {plan.Arguments}".TrimEnd());
            foreach (var note in plan.Notes)
            {
                DebugLog.AppendLine(note);
            }

            Debugger.JustMyCode = Workbench.Settings.GetBoolean(JustMyCodeSetting, true);
            Debugger.StepFiltering = Workbench.Settings.GetBoolean(StepFilteringSetting, true);
            Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
            if (plan.Wsl is null && LaunchPlanner.PageDebugTarget(profile, Workbench.Settings.GetBoolean(JavaScriptDebugSetting, true)) is { } page)
            {
                // A Blazor Web App under the Codalus debugger: it launches the server, and the IDE takes edits to the browser
                // (ADR 0090).
                if (await TryStartBrowserHotReloadDebuggingAsync(project, plan, page).ConfigureAwait(true))
                {
                    return;
                }

                // A Blazor Web App with Hot Reload (#75): the server under dotnet watch, the debugger attached to it.
                var decision = await HotReloadDebugDecisionAsync(project).ConfigureAwait(true);
                if (decision.Mode is HotReloadDebugMode.Watched or HotReloadDebugMode.PageOnly)
                {
                    await StartWatchedServerDebuggingAsync(project, plan, page, decision.Mode == HotReloadDebugMode.PageOnly, decision.Reason).ConfigureAwait(true);
                    return;
                }

                if (decision.Reason is { } reason)
                {
                    DebugLog.AppendLine(reason);
                    StatusBar.ShowMessage(Localizer.Get("msg.debug.withoutHotReload", "Debugging without Hot Reload: see the Debug Console for why."), TimeSpan.FromSeconds(6));
                }

                // The server and its page in one session (ADR 0027).
                await StartCompoundDebuggingAsync(project, plan, page).ConfigureAwait(true);
                return;
            }

            var name = Path.GetFileNameWithoutExtension(project);
            var debugLaunch = plan.Wsl is not null
                ? await WslLaunchAsync(name, plan).ConfigureAwait(true)
                : new DebugLaunch(name, plan) { Console = profile?.CommandName == LaunchProfile.RoslynComponent ? DebugConsoleKind.Internal : ConsoleFor(info) };
            if (debugLaunch is null)
            {
                return;
            }

            debugLaunch = debugLaunch with { StopAtEntry = launch.StopAtEntry, Project = project }; // Step Into New Instance (#547)
            if (launch.IsCanceled)
            {
                return;
            }

            _pendingBrowserUrl = plan.BrowserUrl;
            await Debugger.LaunchAsync([debugLaunch], CancellationToken.None, joinable: true).ConfigureAwait(true); // Start New Instance adds to it (#547)
            OpenBrowserLater();
        }
        catch (RunNotStartedException)
        {
            // Said already, with what to do (.NET to install in WSL).
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException or IOException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debug.couldNotStartDebugging", "Could not start debugging {0}: {1}", Path.GetFileNameWithoutExtension(project), ex.Message));
        }
    }

    /// <summary>Debug → Attach to Process: the .NET processes first.</summary>
    public async Task AttachToProcessAsync(string? argument = null)
    {
        if (Debugger.IsActive && !Debugger.CanAddLaunch)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.debug.aDebugSessionIsAlreadyRunning", "A debug session is already running."), TimeSpan.FromSeconds(4));
            return;
        }

        int processId;
        if (argument is not null && int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
        {
            processId = id;
        }
        else
        {
            var processes = await Task.Run(ProcessList.Get).ConfigureAwait(true);
            var items = processes.Select(p => new QuickPickItem($"{p.Name} ({p.Id.ToString(CultureInfo.InvariantCulture)})")
            {
                Tag = p.Id,
                Detail = p.Runtime is { } runtime ? runtime + (p.Title is null ? string.Empty : " · " + p.Title) : p.Title,
            }).ToList();
            if (await Palette.ShowAsync(items, Localizer.Get("msg.debug.attachToAProcess", "Attach to a process (.NET processes are listed first)")).ConfigureAwait(true) is not { Tag: int picked })
            {
                return;
            }

            processId = picked;
        }

        if (Debugger.IsActive && Debugger.Processes.Any(p => p.Id == processId && !p.Ended && p.Target is null))
        {
            StatusBar.ShowMessage(Localizer.Format("msg.debug.alreadyDebugged", "Process {0} is debugged already.", processId.ToString(CultureInfo.InvariantCulture)), TimeSpan.FromSeconds(4));
            return;
        }

        try
        {
            ClearDebugLogForNewSession(); // a session's attach adds to it (#547)
            DebugLog.AppendLine($"Attaching to process {processId.ToString(CultureInfo.InvariantCulture)}…");
            Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
            await Debugger.AttachAsync(processId, CancellationToken.None).ConfigureAwait(true);
            RememberAttached(processId);
        }
        catch (InvalidOperationException ex)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debug.couldNotAttachToProcess", "Could not attach to process {0}: {1}", processId.ToString(CultureInfo.InvariantCulture), ex.Message));
        }
    }

    public async Task RestartDebuggingAsync()
    {
        if (!Debugger.IsActive || Debugger.IsAttached)
        {
            return;
        }

        // The session's programs come back (#547): what it began with (F5's startup projects, or the project Start New
        // Instance began it with), then each project Start New Instance added, as they were added.
        var first = _sessionProject;
        var joined = _joinedInstances.Select(i => i.Project).ToList();
        await Debugger.StopAsync().ConfigureAwait(true);
        if (WatchedServerDebugSession is { } watched)
        {
            // dotnet watch and its server end first, so the port is free for the next start (#75).
            await watched.Completion.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(true);
        }

        if (first is null)
        {
            await StartDebuggingAsync().ConfigureAwait(true);
        }
        else
        {
            await StartNewInstanceAsync(first, stopAtEntry: false).ConfigureAwait(true);
        }

        await RejoinInstancesAsync(joined).ConfigureAwait(true);
    }

    /// <summary>
    /// Stop Debugging (Shift+F5 while debugging): the session ends, and a project Start New Instance is still building
    /// to add to it doesn't start (#547).
    /// </summary>
    public Task StopDebuggingAsync()
    {
        CancelLaunch();
        return Debugger.StopAsync();
    }

    // ------------------------------------------------------------------ breakpoints

    /// <summary>F9: toggles a breakpoint on the caret's line of the active editor.</summary>
    public void ToggleBreakpoint()
    {
        if (ActiveEditor is { Controller: { } controller } editor && !editor.Model.IsReadOnly)
        {
            Debugger.Breakpoints.Toggle(editor.Model.Path, controller.Editor.TextArea.Caret.Line);
        }
    }

    /// <summary>Ctrl+F9: enables or disables the breakpoint on the caret's line.</summary>
    public void ToggleBreakpointEnabled()
    {
        if (ActiveEditor is { Controller: { } controller } editor
            && Debugger.Breakpoints.At(editor.Model.Path, controller.Editor.TextArea.Caret.Line) is { } breakpoint)
        {
            Debugger.Breakpoints.Set(breakpoint with { Enabled = !breakpoint.Enabled });
        }
    }

    /// <summary>Sets the condition, hit count, filter and log message of the breakpoint on the caret's line (adding one if needed).</summary>
    public async Task EditBreakpointAsync()
    {
        if (ActiveEditor is not { Controller: { } controller } editor)
        {
            return;
        }

        var line = controller.Editor.TextArea.Caret.Line;
        var breakpoint = Debugger.Breakpoints.At(editor.Model.Path, line) ?? new BreakpointSpec(editor.Model.Path, line);
        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

        var next = Localizer.Get("msg.debug.next", "Next");
        var cancel = Localizer.Get("msg.debug.cancel", "Cancel");
        var condition = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Format("msg.debug.breakpointAtLineCondition", "Breakpoint at line {0}: condition", line.ToString(CultureInfo.InvariantCulture)),
            Localizer.Get("msg.debug.breakOnlyWhenThisExpressionIsTrue", "Break only when this C# expression is true (leave empty for always):"),
            [next, cancel]) { Input = breakpoint.Condition ?? string.Empty }).ConfigureAwait(true);
        if (condition.Button != next)
        {
            return;
        }

        var hits = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.debug.hitCount", "Hit count"),
            Localizer.Get("msg.debug.breakOnTheNthHit", "Break on the n-th hit (\"n\"), from the n-th hit on (\">= n\") or on every n-th hit (\"% n\"). Leave empty for every hit:"),
            [next, cancel])
        {
            Input = breakpoint.HitCondition ?? string.Empty,
            Validate = text => Clean(text) is not { } t || System.Text.RegularExpressions.Regex.IsMatch(t, @"^(==|>=|%)?\s*\d+$") ? null : Localizer.Get("msg.debug.useNOrN", "Use n, >= n or % n."),
        }).ConfigureAwait(true);
        if (hits.Button != next)
        {
            return;
        }

        var filter = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.debug.filter", "Filter"),
            Localizer.Get("msg.debug.breakOnlyOnTheseThreads", "Break only on these threads or processes, e.g. ThreadName = \"Worker\" || ThreadId = 12 (ThreadId, ThreadName, ProcessId, ProcessName with =, != , &, ||, !). Leave empty for all:"),
            [next, cancel])
        {
            Input = breakpoint.Filter ?? string.Empty,
            Validate = text => Clean(text) is not { } t || BreakpointFilter.TryParse(t, out _, out var error) ? null : error,
        }).ConfigureAwait(true);
        if (filter.Button != next)
        {
            return;
        }

        var ok = Localizer.Get("msg.debug.ok", "OK");
        var log = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.debug.logMessage", "Log message"),
            Localizer.Get("msg.debug.makeItALogpoint", "Make it a logpoint: write this message (with {expressions}, $FUNCTION and $TID) and continue, instead of breaking. Leave empty to break:"),
            [ok, cancel]) { Input = breakpoint.LogMessage ?? string.Empty }).ConfigureAwait(true);
        if (log.Button != ok)
        {
            return;
        }

        Debugger.Breakpoints.Set(breakpoint with { Condition = Clean(condition.Input), HitCondition = Clean(hits.Input), Filter = Clean(filter.Input), LogMessage = Clean(log.Input) });
    }

    public async Task DeleteAllBreakpointsAsync()
    {
        if (Debugger.Breakpoints.All.Count == 0)
        {
            return;
        }

        var delete = Localizer.Get("msg.debug.delete", "Delete");
        var choice = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.debug.deleteAllBreakpoints", "Delete all breakpoints?"), Localizer.Format("msg.debug.breakpointsWillBeDeleted", "{0} breakpoint(s) will be deleted.", Debugger.Breakpoints.All.Count.ToString(CultureInfo.InvariantCulture)), [delete, Localizer.Get("msg.debug.cancel", "Cancel")])).ConfigureAwait(true);
        if (choice.Button == delete)
        {
            Debugger.Breakpoints.Clear();
        }
    }


    /// <summary>Adds the selection (or the expression under the caret) to the Watch window.</summary>
    public async Task AddWatchAsync(string? expression = null)
    {
        if (expression is null && ActiveEditor is { Controller: { } controller })
        {
            var selection = controller.Editor.SelectedText;
            expression = selection.Length > 0 && !selection.Contains('\n', StringComparison.Ordinal) ? selection : controller.ExpressionAt(controller.Editor.CaretOffset);
        }

        if (expression is null)
        {
            return;
        }

        Layout.ShowToolWindow(WatchViewModel.ToolWindowId, focus: false);
        await Watch.AddAsync(expression).ConfigureAwait(true);
    }

    // ------------------------------------------------------------------ state

    private void OnDebugStateChanged()
    {
        var state = Debugger.State;
        Workbench.Context.Set("debugActive", state != DebugState.Idle);
        Workbench.Context.Set("debugAttached", state != DebugState.Idle && Debugger.IsAttached);
        StatusBar.IsDebugging = state != DebugState.Idle;
        Workbench.Context.Set("debugStopped", state == DebugState.Stopped);
        Workbench.Context.Set("debugRunning", state == DebugState.Running);
        Toolbar.SetDebugState(state != DebugState.Idle, state == DebugState.Stopped, Runs.Running.Count > 0);
        if (state != DebugState.Idle)
        {
            // Plugins with debugger visualizers (proposed API 0.2.7) start with the first session.
            _ = Plugins.ActivateByEventAsync("onDebug", CancellationToken.None);
        }

        Workbench.Context.Set("debugCanDetach", Debugger.CanDetach);
        Workbench.Context.Set("debugCanAddProgram", state != DebugState.Idle && Debugger.CanAddLaunch);
        UpdateDebuggerAbilities();
        if (state == DebugState.Idle)
        {
            Workbench.StatusBar.Remove(DebugStatusItem);
            _pendingBrowserUrl = null;
            lock (_stdoutLine)
            {
                _stdoutLine.Clear();
            }

            _pendingBrowserUrls.Clear();
            ForgetJoinedInstances();
            return;
        }

        var text = state switch
        {
            DebugState.Starting => Localizer.Get("msg.debug.statusStarting", "$(debug) Starting…"),
            DebugState.Stopped => Localizer.Get("msg.debug.statusPaused", "$(debug) Paused"),
            _ => Debugger.IsAttached ? Localizer.Get("msg.debug.statusDebuggingAttached", "$(debug) Debugging (attached)") : Localizer.Get("msg.debug.statusDebugging", "$(debug) Debugging"),
        };
        Workbench.StatusBar.Set(new StatusBarItem(DebugStatusItem, text, StatusBarAlignment.Left, 47, ContributionSource.Shell.Id)
        {
            Command = state == DebugState.Stopped ? "debug.continue" : "debug.stop",
            Tooltip = state == DebugState.Stopped ? Localizer.Get("msg.debug.clickToContinue", "Click to continue (F5)") : Localizer.Get("msg.debug.clickToStopDebugging", "Click to stop debugging (Shift+F5)"),
        });
    }

    private static async Task<bool> SourceExistsAsync(string path)
    {
        try
        {
            return await FileSystems.FileExistsAsync(path, CancellationToken.None).ConfigureAwait(true);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private async Task OnDebugStoppedAsync(StopInfo stop)
    {
        // The IDE comes to the front where the program stopped, as F10 and F11 go to it (the browser or the program's
        // window often has the focus: F11 there was the browser's full screen).
        Window?.BringToFront();
        if (!_debugWindowsShown)
        {
            // Locals last, in front of the tabs they share: a debugger window behind another reads nothing at a stop (M56).
            _debugWindowsShown = true;
            Layout.ShowToolWindow(CallStackViewModel.ToolWindowId, focus: false);
            Layout.ShowToolWindow(VariablesViewModel.LocalsWindowId, focus: false);
        }

        if (stop.Reason == "exception")
        {
            var details = stop.Exception?.Details;
            var type = details?.TypeName ?? stop.Exception?.ExceptionId ?? "Exception";
            var message = details?.Message ?? stop.Exception?.Description ?? stop.Description ?? string.Empty;
            DebugLog.AppendLine($"Exception thrown: '{type}': {message}");
            StatusBar.ShowMessage(Localizer.Format("msg.debug.exceptionThrown", "Exception thrown: {0}: {1}", type, message), TimeSpan.FromSeconds(10));
        }

        ShowXamlStop(stop);

        // Through the file system that holds it: a remote window's sources are the server's (M21).
        if (Debugger.SelectedFrame is { Source.Path: { } path } frame && await SourceExistsAsync(path).ConfigureAwait(true))
        {
            await OpenFileAsync(path, preview: false, new Position(Math.Max(0, frame.Line - 1), Math.Max(0, frame.Column - 1))).ConfigureAwait(true);
        }
        else
        {
            StatusBar.ShowMessage(Localizer.Get("msg.debug.theProgramIsPausedInCode", "The program is paused in code without source (external code)."), TimeSpan.FromSeconds(6));
        }
    }
}
