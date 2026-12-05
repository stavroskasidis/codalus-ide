using System.Globalization;
using Codalus.Debugging;
using Codalus.Platform;
using Codalus.Projects.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Build;
using Codalus.Workbench.Containers;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.Debugging.Remote;
using Codalus.Workbench.Terminal;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Debugger sessions (M14c, ADR 0039): multiple startup projects in one session, programs in the integrated terminal,
/// attaching over SSH, in containers and in WSL, the WSL launch profile, and Just-In-Time debugging through crash dumps.
/// </summary>
public sealed partial class ShellHost
{
    /// <summary>
    /// Where a debugged console or web app's console is: <c>internalConsole</c> (the Debug Console),
    /// <c>integratedTerminal</c>, or <c>externalConsole</c> (a console window of its own, Windows' default, as a classic IDE).
    /// </summary>
    public const string DebugConsoleSetting = "debug.console";

    /// <summary>
    /// A console window on Windows, as a classic IDE; the integrated terminal elsewhere (#648), so each program of a
    /// session of several has a console of its own, with input, as each has a window on Windows.
    /// </summary>
    public static string DefaultDebugConsole => OperatingSystem.IsWindows() ? "externalConsole" : "integratedTerminal";

    private CrashDumpWatcher? _crashWatcher;
    private (RemoteTarget Target, RemoteProcess Process)? _lastRemote;
    private string _lastSshDestination = string.Empty;
    private readonly Queue<string> _pendingBrowserUrls = new();

    /// <summary>Starts debugged programs in the integrated terminal.</summary>
    public TerminalLauncher DebugTerminal { get; private set; } = null!;

    /// <summary>netcoredbg on remote targets: found, or copied there with consent.</summary>
    public RemoteDebuggers RemoteDebuggers { get; private set; } = null!;

    /// <summary>Just-In-Time debugging: crash dumps of the user's .NET programs, offered for opening (tests replace the user environment).</summary>
    public JitDebugging Jit { get; internal set; } = null!;

    private void InitializeDebugSessions()
    {
        DebugTerminal = new TerminalLauncher(Terminals, session => Ui.Post(() =>
        {
            Layout.ShowToolWindow(TerminalViewModel.ToolWindowId, focus: false);
            TerminalWindow.Show(session);
        }));
        Debugger.Terminal = DebugTerminal;
        Debugger.ConsoleWindows = OperatingSystem.IsWindows() ? new ConsoleWindowLauncher() : null;
        Debugger.StartupHook = HeldLaunch.ResolveHook();
        var cache = Environment.GetEnvironmentVariable(NodeCacheVariable) is { Length: > 0 } shared ? shared : Paths.Cache;
        RemoteDebuggers = new RemoteDebuggers(cache) { Downloads = Downloads };
        InitializeDebuggerBundles();
        Jit = new JitDebugging(JitDebugging.ForThisSystem(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), Path.Combine(Paths.Logs, "crash-dumps"));
        _ = Task.Run(() =>
        {
            try
            {
                if (Jit.IsRegistered)
                {
                    Ui.Post(StartCrashWatcher);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                Workbench.Log.AppendLine("[jit] " + ex.Message);
            }
        });
    }

    /// <summary>
    /// The console of a debugged program: the terminal for console apps when <c>debug.console</c> says so. On macOS only
    /// under the Codalus debugger (<c>debug.adapter</c>, M54b), whose launcher starts the program there: netcoredbg can't
    /// attach to a program held at startup on macOS, so with it the Debug Console it is. `TODO(issue)`.
    /// </summary>
    private DebugConsoleKind ConsoleFor(RunInfo info)
    {
        var console = Workbench.Settings.GetString(DebugConsoleSetting, DefaultDebugConsole);
        if (console is not ("integratedTerminal" or "externalConsole") || !string.Equals(info.OutputType, "Exe", StringComparison.OrdinalIgnoreCase))
        {
            return DebugConsoleKind.Internal;
        }

        if (console == "externalConsole")
        {
            if (OperatingSystem.IsWindows())
            {
                return DebugConsoleKind.Window;
            }

            DebugLog.AppendLine("Console windows are for Windows: the program uses the Debug Console.");
            return DebugConsoleKind.Internal;
        }

        if (OperatingSystem.IsMacOS() && !Debugger.UsesCodalusAdapter)
        {
            DebugLog.AppendLine("The integrated terminal isn't available for debugging with netcoredbg on macOS: the program uses the Debug Console (the Codalus debugger, debug.adapter, starts it there).");
            return DebugConsoleKind.Internal;
        }

        return DebugConsoleKind.Terminal;
    }

    // ------------------------------------------------------------------ multiple startup projects

    /// <summary>
    /// Start (F5) or Start Without Debugging (Ctrl+F5) with multiple startup projects: the solution builds once, then
    /// the projects start in order; those debugged share one session.
    /// </summary>
    public async Task StartStartupProjectsAsync(bool debug)
    {
        var targets = Runs.StartupTargets;
        if (targets.Count == 0)
        {
            Workbench.Notifications.Warning(Localizer.Get("msg.debugSessions.noStartupProjectIsSetTo", "No startup project is set to start. Choose them in Configure Startup Projects."));
            return;
        }

        // WinForms and WPF apps off Windows (M40a): said once each, and the others start.
        var windowsOnly = targets.Where(t => WindowsOnlyReason(t.Project) is not null).ToList();
        foreach (var target in windowsOnly)
        {
            WarnIfWindowsOnly(target.Project);
        }

        targets = [.. targets.Except(windowsOnly)];
        if (targets.Count == 0)
        {
            return;
        }

        if (!await BuildAsync(BuildTargets.Build, null).ConfigureAwait(true))
        {
            if (Builds.LastBuild is { Result: { Canceled: false, Errors: > 0 } })
            {
                StatusBar.ShowMessage(Localizer.Get("msg.debugSessions.theBuildFailedSoTheStartup", "The build failed, so the startup projects did not start."), TimeSpan.FromSeconds(6));
            }

            return;
        }

        var launches = new List<DebugLaunch>();
        ClearDebugLogForNewSession();
        _pendingBrowserUrls.Clear();
        foreach (var target in targets)
        {
            var name = Path.GetFileNameWithoutExtension(target.Project);
            try
            {
                var (containerInfo, containerProfiles, _) = await Runs.GetProfilesAsync(target.Project, CancellationToken.None).ConfigureAwait(true);
                if (RunService.ResolveProfile(target, containerProfiles) is { } containerProfile && IsContainerProfile(containerProfile))
                {
                    // A container runs on its own (ADR 0042): debugged, it is a session of its own after this one.
                    await StartInContainerAsync(target.Project, containerInfo, containerProfile, debug: false).ConfigureAwait(true);
                    continue;
                }

                // .NET Framework apps (M43b) are debugged too: the debug service starts the desktop-CLR adapter for their .exe.
                if (debug && target.Action == StartupAction.Start)
                {
                    var (info, profiles, error) = await Runs.GetProfilesAsync(target.Project, CancellationToken.None).ConfigureAwait(true);
                    if (error is not null)
                    {
                        DebugLog.AppendLine($"[{name}] Ignoring the launch settings: {error}");
                    }

                    var plan = await Runs.LaunchPlanAsync(info, RunService.ResolveProfile(target, profiles), CancellationToken.None).ConfigureAwait(true);
                    var launch = plan.Wsl is not null
                        ? await WslLaunchAsync(name, plan).ConfigureAwait(true)
                        : new DebugLaunch(name, plan) { Console = ConsoleFor(info) };
                    if (launch is null)
                    {
                        continue;
                    }

                    DebugLog.AppendLine($"[{name}] > {plan.FileName} {plan.Arguments}".TrimEnd());
                    if (plan.BrowserUrl is { } url)
                    {
                        _pendingBrowserUrls.Enqueue(url);
                    }

                    launches.Add(launch with { Project = target.Project });
                }
                else
                {
                    var program = await Runs.StartAsync(target.Project, RunsInConsoleWindow, CancellationToken.None, entry: target).ConfigureAwait(true);
                    if (program.Channel is { } channel && launches.Count == 0 && !debug)
                    {
                        Workbench.Output.Show(channel);
                    }
                }
            }
            catch (RunNotStartedException)
            {
                // Said already, with what to do (.NET to install in WSL): the other projects start.
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException)
            {
                Workbench.Notifications.Error(Localizer.Format("msg.debugSessions.couldNotStart", "Could not start {0}: {1}", name, ex.Message));
            }
        }

        if (launches.Count == 0)
        {
            return;
        }

        Debugger.JustMyCode = Workbench.Settings.GetBoolean(JustMyCodeSetting, true);
        Debugger.StepFiltering = Workbench.Settings.GetBoolean(StepFilteringSetting, true);
        Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
        try
        {
            await Debugger.LaunchAsync(launches, CancellationToken.None, joinable: true).ConfigureAwait(true); // Start New Instance adds to it (#547)
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debugSessions.couldNotStartDebugging", "Could not start debugging {0}: {1}", launches[0].Name, ex.Message));
        }
    }

    /// <summary>Configure Startup Projects: single or multiple startup projects, with each one's action and launch profile.</summary>
    public StartupProjectsViewModel? OpenStartupProjects()
    {
        if (!RequireTrustedSolution(Localizer.Get("msg.debugSessions.startupProjectsFeature", "Startup projects")))
        {
            return null;
        }

        return OpenManagement(
            "startupProjects",
            () => new StartupProjectsViewModel(Runs, Solutions, () => Ui.Post(SaveEditorSession)),
            _ => Localizer.Get("msg.debugSessions.startupProjectsTitle", "Startup Projects"));
    }

    // ------------------------------------------------------------------ WSL launch profile

    /// <summary>
    /// The debug launch of a <c>WSL2</c> profile's plan: netcoredbg in the distribution (copied there on first use),
    /// launching the distribution's <c>dotnet</c> (<see cref="PrepareWslAsync"/>'s) on the build output through
    /// <c>/mnt</c>. Null when the user declined or something is missing (it was reported).
    /// </summary>
    private async Task<DebugLaunch?> WslLaunchAsync(string name, LaunchPlan plan)
    {
        var wsl = plan.Wsl!;
        var target = new WslTarget(wsl.Distribution);
        var debugger = await EnsureRemoteDebuggerAsync(target).ConfigureAwait(true);
        if (debugger is null)
        {
            return null;
        }

        // The distribution's dotnet that has the app's frameworks, picked as the plan was made (PrepareWslAsync).
        var arguments = new LaunchArguments(wsl.Program, [.. wsl.Arguments], wsl.WorkingDirectory, new Dictionary<string, string>(plan.Environment));
        var map = new SourceMap(SourceFileMap(), SolutionFiles());
        UseRemoteCompanion(RemoteShell.Companion(target, debugger));
        return new DebugLaunch(name, plan) { Remote = new RemoteLaunch(RemoteShell.Adapter(target, debugger), arguments, map, target.Display) };
    }

    // ------------------------------------------------------------------ remote attach

    /// <summary>
    /// Attach to a Process on a remote target: over SSH, in a Docker or Podman container, or in a WSL distribution
    /// (Windows). <paramref name="argument"/> may name the kind (<c>ssh</c>, <c>container</c>, <c>wsl</c>).
    /// </summary>
    public async Task AttachToRemoteProcessAsync(string? argument = null)
    {
        if (Debugger.IsActive && !Debugger.CanAddLaunch)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.debugSessions.aDebugSessionIsAlreadyRunning", "A debug session is already running."), TimeSpan.FromSeconds(4));
            return;
        }

        var kind = argument;
        if (kind is null)
        {
            List<QuickPickItem> kinds =
            [
                new(Localizer.Get("msg.debugSessions.ssh", "SSH…")) { Tag = "ssh", Detail = Localizer.Get("msg.debugSessions.sshDetail", "A Linux or macOS machine, through your ssh and its keys") },
                new(Localizer.Get("msg.debugSessions.dockerOrPodmanContainer", "Docker or Podman container…")) { Tag = "container", Detail = Localizer.Format("msg.debugSessions.containerDetail", "A running container, through {0} exec", string.Join(' ', AttachContainerTool)) },
            ];
            if (OperatingSystem.IsWindows())
            {
                kinds.Add(new QuickPickItem(Localizer.Get("msg.debugSessions.wslDistribution", "WSL distribution…")) { Tag = "wsl", Detail = Localizer.Get("msg.debugSessions.wslDetail", "A Linux distribution of the Windows Subsystem for Linux") });
            }

            if (await Palette.ShowAsync(kinds, Localizer.Get("msg.debugSessions.attachToAProcessOn", "Attach to a process on…")).ConfigureAwait(true) is not { Tag: string picked })
            {
                return;
            }

            kind = picked;
        }

        RemoteTarget? target;
        try
        {
            target = kind switch
            {
                "ssh" => await PickSshTargetAsync().ConfigureAwait(true),
                "container" => await PickContainerAsync().ConfigureAwait(true),
                "wsl" => await PickWslAsync().ConfigureAwait(true),
                _ => null,
            };
        }
        catch (InvalidOperationException ex)
        {
            Workbench.Notifications.Error(ex.Message);
            return;
        }

        if (target is not null)
        {
            await AttachToRemoteAsync(target, processName: null).ConfigureAwait(true);
        }
    }

    private async Task<RemoteTarget?> PickSshTargetAsync()
    {
        var destination = await Dialogs.InputAsync(
            Localizer.Get("msg.debugSessions.attachOverSsh", "Attach over SSH"),
            Localizer.Get("msg.debugSessions.theMachineUserHostWithPort", "The machine: user@host, with :port if it isn't 22. Your ssh, its keys and ~/.ssh/config are used; netcoredbg is copied there on first use."),
            _lastSshDestination,
            text => SshTarget.Parse(text) is null ? Localizer.Get("msg.debugSessions.enterUserAtHost", "Enter user@host or user@host:port.") : null).ConfigureAwait(true);
        if (destination is null || SshTarget.Parse(destination) is not { } target)
        {
            return null;
        }

        _lastSshDestination = destination.Trim();
        return target;
    }

    /// <summary>
    /// The container CLI attaching goes through: <c>debug.containerTool</c> when set, else the Containers window's engine
    /// (<c>containers.tool</c>, or Docker or Podman, whichever is there), not always <c>docker</c>. The setting is empty
    /// unless the user sets it: its default was <c>docker</c>, which made the Containers window's engine unreachable.
    /// </summary>
    internal IReadOnlyList<string> AttachContainerTool =>
        Workbench.Settings.GetString(RemoteTargets.ContainerToolSetting) is { Length: > 0 } own ? RemoteTargets.ContainerTool(own) : ContainerEngine.Tool;

    private async Task<RemoteTarget?> PickContainerAsync()
    {
        var tool = AttachContainerTool;
        IReadOnlyList<ContainerInfo> containers;
        try
        {
            containers = await RemoteTargets.ContainersAsync(tool, CancellationToken.None).ConfigureAwait(true);
        }
        catch (InvalidOperationException ex)
        {
            // No engine to list containers from is the machine's state, not a failure: say so and how to get one, as the
            // Containers window does (a daemon that isn't running made 'docker ps' fail with its raw message, an error).
            if (await NoContainerEngineAsync(tool, ex).ConfigureAwait(true) is not { } none)
            {
                throw;
            }

            Workbench.Notifications.Info(none);
            return null;
        }

        if (containers.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.debugSessions.noContainersAreRunningPs", "No containers are running ({0} ps).", string.Join(' ', tool)), TimeSpan.FromSeconds(5));
            return null;
        }

        var items = containers.Select(c => new QuickPickItem(c.Name) { Tag = c.Name, Detail = $"{c.Image} · {c.Id}" }).ToList();
        return await Palette.ShowAsync(items, Localizer.Get("msg.debugSessions.attachInAContainer", "Attach to a process in a container")).ConfigureAwait(true) is { Tag: string container }
            ? new ContainerTarget(container, tool)
            : null;
    }

    /// <summary>
    /// What to tell the user when <paramref name="tool"/> couldn't list containers because no engine answers it (the CLI
    /// isn't installed, or its daemon or machine isn't running), as the Containers window does; null when the engine
    /// answers, and <paramref name="failure"/> is a real error.
    /// </summary>
    private async Task<string?> NoContainerEngineAsync(IReadOnlyList<string> tool, InvalidOperationException failure)
    {
        var engine = new ContainerEngine(tool);
        var setting = Workbench.Settings.GetString(RemoteTargets.ContainerToolSetting) is { Length: > 0 } ? RemoteTargets.ContainerToolSetting : ContainerEngine.ToolSetting;
        if (failure.InnerException is System.ComponentModel.Win32Exception)
        {
            return Localizer.Format("msg.debugSessions.noContainerEngineIsInstalled", "No container engine is installed: {0} isn't on the PATH. Install Docker or Podman, or choose the engine in the '{1}' setting.", engine.Name, setting);
        }

        return (await engine.ServerOsAsync(CancellationToken.None).ConfigureAwait(true)).Os is null
            ? Localizer.Format("msg.debugSessions.noContainerEngineIsRunning", "No container engine is running: {0} doesn't answer. Start Docker or Podman (or 'podman machine start'), or choose the engine in the '{1}' setting.", engine.Name, setting)
            : null;
    }

    private async Task<RemoteTarget?> PickWslAsync()
    {
        var distributions = await RemoteTargets.WslDistributionsAsync(CancellationToken.None).ConfigureAwait(true);
        if (distributions.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.debugSessions.noWslDistributionsAreInstalled", "No WSL distributions are installed."), TimeSpan.FromSeconds(5));
            return null;
        }

        var items = distributions.Select((d, i) => new QuickPickItem(d) { Tag = d, Detail = i == 0 ? Localizer.Get("msg.debugSessions.defaultDistribution", "default") : null }).ToList();
        return await Palette.ShowAsync(items, Localizer.Get("msg.debugSessions.attachInAWslDistribution", "Attach to a process in a WSL distribution")).ConfigureAwait(true) is { Tag: string distribution }
            ? new WslTarget(distribution)
            : null;
    }

    /// <summary>Lists <paramref name="target"/>'s processes (.NET first), and attaches to the one picked (or named <paramref name="processName"/>).</summary>
    public async Task<bool> AttachToRemoteAsync(RemoteTarget target, string? processName, int? processId = null, RemoteProcess? again = null)
    {
        UseAskpassForSsh();
        IReadOnlyList<RemoteProcess> processes;
        try
        {
            StatusBar.ShowMessage(Localizer.Format("msg.debugSessions.listingTheProcessesOf", "Listing the processes of {0}…", target.Display), TimeSpan.FromSeconds(10));
            processes = await RemoteShell.ProcessesAsync(target, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            Workbench.Notifications.Error(ex.Message);
            return false;
        }

        var process = processId is { } id ? processes.FirstOrDefault(p => p.Id == id)
            : again is not null ? RemoteShell.FindAgain(processes, again)
            : processName is not null ? processes.FirstOrDefault(p => p.Name == processName && p.IsDotnet)
            : null;
        if (process is null)
        {
            var items = processes.Select(p => new QuickPickItem($"{p.Name} ({p.Id.ToString(CultureInfo.InvariantCulture)})")
            {
                Tag = p,
                Detail = (p.IsDotnet ? ".NET · " : string.Empty) + p.CommandLine,
            }).ToList();
            if (await Palette.ShowAsync(items, Localizer.Format("msg.debugSessions.attachToAProcessOnTarget", "Attach to a process on {0} (.NET processes are listed first)", target.Display)).ConfigureAwait(true) is not { Tag: RemoteProcess picked })
            {
                return false;
            }

            process = picked;
        }

        var debugger = await EnsureRemoteDebuggerAsync(target).ConfigureAwait(true);
        if (debugger is null)
        {
            return false;
        }

        try
        {
            ClearDebugLogForNewSession();
            DebugLog.AppendLine($"Attaching to {process.Name} ({process.Id.ToString(CultureInfo.InvariantCulture)}) on {target.Display} through {debugger.Path}…");
            Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
            Debugger.JustMyCode = Workbench.Settings.GetBoolean(JustMyCodeSetting, true);
            Debugger.StepFiltering = Workbench.Settings.GetBoolean(StepFilteringSetting, true);
            var map = new SourceMap(SourceFileMap(), SolutionFiles());
            UseRemoteCompanion(RemoteShell.Companion(target, debugger));
            await Debugger.AttachAsync(process.Id, CancellationToken.None, new RemoteAttach(RemoteShell.Adapter(target, debugger), map, target.Display), process.Name).ConfigureAwait(true);
            _lastRemote = (target, process);
            _lastAttached = null;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debugSessions.couldNotAttachToOn", "Could not attach to {0} on {1}: {2}", process.Name, target.Display, ex.Message));
            return false;
        }
    }

    /// <summary>Reattach (Shift+Alt+P) after a remote attach: the same target and process name.</summary>
    private async Task<bool> ReattachRemoteAsync()
    {
        if (_lastRemote is not { } last)
        {
            return false;
        }

        // The same program, else the picker: by name alone it could be any "dotnet" there.
        await AttachToRemoteAsync(last.Target, processName: null, again: last.Process).ConfigureAwait(true);
        return true;
    }

    /// <summary>
    /// The debug companion on the machine of the remote session being started (M58b, ADR 0094): the Codalus debugger's
    /// bundle there in its companion mode, which reads the program's modules for <c>[DebuggerDisplay]</c>, hidden
    /// members and the members' kinds. Null for a local session, and under netcoredbg (the values are the debugger's).
    /// </summary>
    private DebugCompanion? _remoteCompanion;

    /// <summary>Starts using <paramref name="launch"/>'s companion for the session's display attributes, or stops (null); the one before is ended.</summary>
    private void UseRemoteCompanion(Codalus.Rpc.ProcessLaunchInfo? launch)
    {
        var previous = Interlocked.Exchange(ref _remoteCompanion, launch is null ? null : new DebugCompanion(() => launch));
        if (previous is not null)
        {
            _ = previous.DisposeAsync().AsTask();
        }
    }

    /// <summary>A type's display attributes from the companion on the target; null when it can't say (it isn't reachable, or the type isn't in those modules).</summary>
    private static async Task<Codalus.Debugging.Companion.TypeDisplayResult?> RemoteTypeDisplayAsync(DebugCompanion remote, string type, IReadOnlyList<string> modules, CancellationToken cancellationToken)
    {
        try
        {
            return await remote.TypeDisplayAsync(type, modules, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// The debugger on <paramref name="target"/>, copied there after the user agrees: the Codalus debugger's bundle when
    /// <c>debug.adapter</c> chooses it and there is one for the target's platform, else netcoredbg (M58b, ADR 0094).
    /// Null when it couldn't be had (reported).
    /// </summary>
    private async Task<RemoteDebugger?> EnsureRemoteDebuggerAsync(RemoteTarget target)
    {
        UseAskpassForSsh();
        try
        {
            return await RemoteDebuggers.EnsureAsync(
                target,
                Debugger.UsesCodalusAdapter,
                question => Dialogs.ConfirmAsync(Localizer.Get("msg.debugSessions.copyTheDebugger", "Copy the Debugger"), question, Localizer.Get("msg.debugSessions.copy", "Copy")),
                new Progress<string>(line => DebugLog.AppendLine(line)),
                CancellationToken.None).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debugSessions.theDebuggerCouldntBeSetUp", "The debugger couldn't be set up on {0}: {1}", target.Display, ex.Message));
            return null;
        }
    }

    /// <summary>SSH passwords and passphrases go through the shell's askpass (ADR 0031), never a console.</summary>
    private void UseAskpassForSsh()
    {
        if (Askpass is { } askpass)
        {
            foreach (var (name, value) in askpass.Environment)
            {
                RemoteShell.Environment[name] = value;
            }
        }
    }

    /// <summary>The <c>debug.sourceFileMap</c> setting: <c>/remote/folder=C:\local\folder</c> entries.</summary>
    private IEnumerable<KeyValuePair<string, string>> SourceFileMap() =>
        Workbench.Settings.GetStrings(RemoteTargets.SourceFileMapSetting)
            .Select(e => e.Split('=', 2))
            .Where(p => p.Length == 2 && p[0].Trim().Length > 0 && p[1].Trim().Length > 0)
            .Select(p => new KeyValuePair<string, string>(p[0].Trim(), p[1].Trim()));

    /// <summary>The solution's source files, for inferring source maps.</summary>
    private List<string> SolutionFiles() =>
        [.. Solutions.Projects.Values.SelectMany(p => p.Items).Where(i => i.Kind is "Compile" or "Content" or "None").Select(i => i.Path).Distinct(SolutionPaths.Comparer)];

    // ------------------------------------------------------------------ Just-In-Time debugging

    /// <summary>
    /// Debug → Just-In-Time Debugging: turns crash dumps of the user's .NET programs on or off, after saying exactly what
    /// changes on this OS (off by default; ADR 0039).
    /// </summary>
    public async Task ConfigureJitDebuggingAsync(string? argument = null)
    {
        bool registered;
        try
        {
            registered = await Task.Run(() => Jit.IsRegistered).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debugSessions.jitStateCouldntBeRead", "Just-In-Time debugging's state couldn't be read: {0}", ex.Message));
            return;
        }

        var turnOn = argument switch { "on" => true, "off" => false, _ => (bool?)null };
        if (turnOn is null)
        {
            var message = registered
                ? Localizer.Format("msg.debugSessions.jitIsOn", "On: .NET programs you start write a dump to {0} when they crash, and Codalus IDE offers to open it. Turning it off removes the variables from {1}.", Jit.DumpFolder, Jit.Environment.Description)
                : Localizer.Format("msg.debugSessions.jitIsOff", "When a .NET program you start crashes, it writes a full dump to {0}, and Codalus IDE offers to open it in the dump view. This sets DOTNET_DbgEnableMiniDump, DOTNET_DbgMiniDumpType and DOTNET_DbgMiniDumpName in {1}, for programs started from now on; no administrator rights are needed. Dumps can be large.", Jit.DumpFolder, Jit.Environment.Description)
                  + (OperatingSystem.IsWindows() ? " " + Localizer.Get("msg.debugSessions.jitNoLiveAttachOnWindows", "Attaching to a crashing program live, as a registered system debugger, would need administrator rights and isn't offered.") : string.Empty);
            var turnOnButton = Localizer.Get("msg.debugSessions.turnOn", "Turn On");
            var turnOffButton = Localizer.Get("msg.debugSessions.turnOff", "Turn Off");
            var answer = await Dialogs.ShowAsync(new DialogRequest(
                Localizer.Get("msg.debugSessions.justInTimeDebugging", "Just-In-Time Debugging"),
                message,
                [registered ? turnOffButton : turnOnButton, Localizer.Get("msg.debugSessions.cancel", "Cancel")])).ConfigureAwait(true);
            if (answer.Button != turnOnButton && answer.Button != turnOffButton)
            {
                return;
            }

            turnOn = answer.Button == turnOnButton;
        }

        try
        {
            await Task.Run(() =>
            {
                if (turnOn == true)
                {
                    Jit.Register();
                }
                else
                {
                    Jit.Unregister();
                }
            }).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or PlatformNotSupportedException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.debugSessions.jitCouldntBeChanged", "Just-In-Time debugging couldn't be changed: {0}", ex.Message));
            return;
        }

        if (turnOn == true)
        {
            StartCrashWatcher();
            StatusBar.ShowMessage(Localizer.Get("msg.debugSessions.justInTimeDebuggingIsOn", "Just-In-Time debugging is on for programs started from now on."), TimeSpan.FromSeconds(6));
        }
        else
        {
            _crashWatcher?.Dispose();
            _crashWatcher = null;
            StatusBar.ShowMessage(Localizer.Get("msg.debugSessions.justInTimeDebuggingIsOff", "Just-In-Time debugging is off."), TimeSpan.FromSeconds(6));
        }
    }

    private void StartCrashWatcher()
    {
        if (_crashWatcher is not null)
        {
            return;
        }

        try
        {
            _crashWatcher = new CrashDumpWatcher(Jit.DumpFolder);
            _crashWatcher.Crashed += (_, dump) => Ui.Post(() => _ = OfferCrashDumpAsync(dump));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Workbench.Log.AppendLine("[jit] The crash-dump folder can't be watched: " + ex.Message);
        }
    }

    private async Task OfferCrashDumpAsync(CrashDump dump)
    {
        var who = dump.ProcessId is { } pid ? $"{dump.Program} (process {pid.ToString(CultureInfo.InvariantCulture)})" : dump.Program;
        var openDump = Localizer.Get("msg.debugSessions.openDump", "Open Dump");
        var showInFolder = Localizer.Get("msg.debugSessions.showInFolder", "Show in Folder");
        var choice = await Workbench.Notifications.Warning(Localizer.Format("msg.debugSessions.crashedAndWroteADump", "{0} crashed and wrote a dump.", who), openDump, showInFolder).Result.ConfigureAwait(true);
        if (choice == openDump)
        {
            await OpenDumpAsync(dump.Path).ConfigureAwait(true);
        }
        else if (choice == showInFolder)
        {
            RevealPath(dump.Path);
        }
    }
}
