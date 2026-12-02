using System.Globalization;
using Codalus.Platform;
using Codalus.Projects.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Build;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Notifications;
using Codalus.Workbench.Projects;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>Build, Rebuild and Clean; the startup project, launch profiles and Run Without Debugging (ADR 0006).</summary>
public sealed partial class ShellHost
{
    public const string SaveAllBeforeBuildSetting = "build.saveAllBeforeBuild";
    public const string ExternalConsoleSetting = "run.externalConsole";

    /// <summary>Run Without Debugging's console: a console window on Windows, as a classic IDE; the Output window elsewhere.</summary>
    public static string DefaultRunConsole => OperatingSystem.IsWindows() ? "externalConsole" : "outputWindow";

    /// <summary>Whether Run Without Debugging opens console windows (Windows; <c>run.console</c>, or the older <c>run.externalConsole</c>).</summary>
    private bool RunsInConsoleWindow =>
        Workbench.Settings.GetString(RunConsoleSetting, DefaultRunConsole) == "externalConsole" || Workbench.Settings.GetBoolean(ExternalConsoleSetting, false);

    private const string BuildStatusItem = "codalus.build";
    private const string StartupStatusItem = "codalus.startup";

    public BuildService Builds { get; private set; } = null!;

    public RunService Runs { get; private set; } = null!;

    private void InitializeBuild()
    {
        Builds = new BuildService(Solutions, Workbench.Output);
        Runs = new RunService(Solutions, Workbench.Output, uri => OpenExternalUrl(uri));
        Runs.PrepareWsl = PrepareWslAsync; // the WSL launch profile's .NET there (M14c)
        Builds.Started += (_, request) =>
        {
            if (Volatile.Read(ref _launch) is { IsCanceled: true })
            {
                Builds.Cancel(); // Stop was pressed before the launch's build started
            }

            Ui.Post(() => OnBuildStarted(request));
        };
        Builds.Finished += (_, completed) => Ui.Post(() => OnBuildFinished(completed));
        Runs.RunningChanged += (_, _) => Ui.Post(UpdateRunState);
        Runs.StartupChanged += (_, _) => Ui.Post(() =>
        {
            UpdateRunState();
            FollowAnalysisProject();
        });
        Solutions.SolutionChanged += (_, _) => Ui.Post(() =>
        {
            UpdateRunState();
            FollowAnalysisProject();
            if (Workbench.Settings.IsModified(XmlSchemasSetting))
            {
                _ = ConfigureLanguagesAsync(); // relative XML schema paths are from the solution's folder
            }
        });
        // Once for a burst of evaluations: the toolbar's startup choices and the analysis scope walk every project.
        var runState = Debouncer(() =>
        {
            UpdateRunState();
            FollowAnalysisProject();
        }, TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));
        Solutions.ProjectChanged += (_, _) => runState.Request();
        UpdateRunState();
    }

    // ------------------------------------------------------------------ build

    /// <summary>
    /// Builds, rebuilds or cleans the solution (<paramref name="project"/> null) or a project. Saves open documents
    /// first (setting <c>build.saveAllBeforeBuild</c>). Returns false when the build failed, was cancelled or didn't run.
    /// </summary>
    public async Task<bool> BuildAsync(string target, string? project)
    {
        if (Solutions.Solution is not { } solution)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.build.openASolutionToBuildIt", "Open a solution to build it."), TimeSpan.FromSeconds(4));
            return false;
        }

        if (!solution.Trusted)
        {
            var trustFolder = Localizer.Get("msg.build.trustFolder", "Trust Folder");
            var notification = Workbench.Notifications.Warning(Localizer.Get("msg.build.buildsRunOnlyInTrustedFolders", "Builds run only in trusted folders."), trustFolder);
            if (await notification.Result.ConfigureAwait(true) == trustFolder)
            {
                await TrustSolutionAsync().ConfigureAwait(true);
            }

            return false;
        }

        if (Builds.IsBuilding)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.build.aBuildIsAlreadyRunning", "A build is already running."), TimeSpan.FromSeconds(4));
            return false;
        }

        if (target != BuildTargets.Clean && WarnIfBuildsOnlyOnWindows(project))
        {
            return false; // a WinUI 3 project off Windows (M44)
        }

        if (Workbench.Settings.GetBoolean(SaveAllBeforeBuildSetting, true))
        {
            await SaveAllAsync().ConfigureAwait(true);
        }

        // Folder mode: the default build task, when tasks.json has one (ADR 0033).
        if (project is null && await FolderBuildTaskAsync(target).ConfigureAwait(true) is { } taskSucceeded)
        {
            return taskSucceeded;
        }

        Workbench.Output.Show(Builds.Channel);
        if (!await BeforeBuildBindingsAsync(target, project).ConfigureAwait(true))
        {
            StatusBar.ShowMessage(Localizer.Get("msg.build.anNpmScriptBoundToThe", "An npm script bound to the build failed, so the build didn't run (see Output → npm)."), TimeSpan.FromSeconds(8));
            return false;
        }

        var result = await Builds.BuildAsync(target, project, CancellationToken.None).ConfigureAwait(true);
        await AfterBuildBindingsAsync(target, project, result.Succeeded).ConfigureAwait(true);
        return result.Succeeded;
    }

    /// <summary>The project a project-level command acts on: the argument, the Solution Explorer's selection, the active document's project, or the startup project.</summary>
    public string? CurrentProject(string? argument = null)
    {
        if (argument is not null)
        {
            return Path.GetFullPath(argument);
        }

        if (Equals(Workbench.Context.GetValue("focusedView"), SolutionExplorerViewModel.ToolWindowId) && Explorer.Selected?.Node.ProjectPath is { } selected)
        {
            return selected;
        }

        if (ActiveEditor?.Model.Path is { } path
            && Solutions.Projects.Values.FirstOrDefault(p => p.Items.Any(i => SolutionService.PathComparer.Equals(i.Path, path))) is { } owner)
        {
            return owner.Path;
        }

        return Explorer.Selected?.Node.ProjectPath ?? Runs.StartupProject;
    }

    public Task<bool> BuildProjectAsync(string target, string? argument = null)
    {
        if (CurrentProject(argument) is not { } project)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.build.selectAProjectToBuild", "Select a project to build."), TimeSpan.FromSeconds(4));
            return Task.FromResult(false);
        }

        return BuildAsync(target, project);
    }

    public void CancelBuild() => Builds.Cancel();

    private void OnBuildStarted(BuildRequest request)
    {
        Workbench.Context.Set("buildRunning", true);
        var what = request.Project is { } project ? Path.GetFileNameWithoutExtension(project) : Localizer.Get("msg.build.solution", "solution");
        if (_launch is { IsCanceled: false })
        {
            Toolbar?.SetLaunching(Localizer.Format("msg.build.launchBuilding", "Building {0}…", what));
        }

        var running = request.Target switch
        {
            BuildTargets.Rebuild => Localizer.Format("msg.build.rebuilding", "Rebuilding {0}…", what),
            BuildTargets.Clean => Localizer.Format("msg.build.cleaning", "Cleaning {0}…", what),
            BuildTargets.Pack => Localizer.Format("msg.build.packing", "Packing {0}…", what),
            _ => Localizer.Format("msg.build.launchBuilding", "Building {0}…", what),
        };
        Workbench.StatusBar.Set(new StatusBarItem(BuildStatusItem, "$(refresh) " + running, StatusBarAlignment.Left, 45, ContributionSource.Shell.Id)
        {
            Command = "build.cancel",
            Tooltip = Localizer.Get("msg.build.clickToCancelTheBuild", "Click to cancel the build (Ctrl+Break)"),
        });
    }

    private void OnBuildFinished(BuildCompleted completed)
    {
        Workbench.Context.Set("buildRunning", false);
        if (_launch is { IsCanceled: false } launch)
        {
            Toolbar?.SetLaunching(launch.Status);
        }

        var result = completed.Result;
        var outcome = (completed.Request.Target, result.Canceled, result.Succeeded) switch
        {
            (BuildTargets.Rebuild, true, _) => Localizer.Get("msg.build.rebuildCancelled", "Rebuild cancelled"),
            (BuildTargets.Rebuild, _, true) => Localizer.Get("msg.build.rebuildSucceeded", "Rebuild succeeded"),
            (BuildTargets.Rebuild, _, _) => Localizer.Get("msg.build.rebuildFailed", "Rebuild failed"),
            (BuildTargets.Clean, true, _) => Localizer.Get("msg.build.cleanCancelled", "Clean cancelled"),
            (BuildTargets.Clean, _, true) => Localizer.Get("msg.build.cleanSucceeded", "Clean succeeded"),
            (BuildTargets.Clean, _, _) => Localizer.Get("msg.build.cleanFailed", "Clean failed"),
            (BuildTargets.Pack, true, _) => Localizer.Get("msg.build.packCancelled", "Pack cancelled"),
            (BuildTargets.Pack, _, true) => Localizer.Get("msg.build.packSucceeded", "Pack succeeded"),
            (BuildTargets.Pack, _, _) => Localizer.Get("msg.build.packFailed", "Pack failed"),
            (_, true, _) => Localizer.Get("msg.build.buildCancelled", "Build cancelled"),
            (_, _, true) => Localizer.Get("msg.build.buildSucceeded", "Build succeeded"),
            _ => Localizer.Get("msg.build.buildFailed", "Build failed"),
        };
        var text = (result.Canceled ? "$(warning) " : result.Succeeded ? "$(check) " : "$(error) ") + outcome;
        var counts = Localizer.Format("msg.build.errorsAndWarnings", "{0} error(s), {1} warning(s)", result.Errors.ToString(CultureInfo.InvariantCulture), result.Warnings.ToString(CultureInfo.InvariantCulture));
        Workbench.StatusBar.Set(new StatusBarItem(BuildStatusItem, text, StatusBarAlignment.Left, 45, ContributionSource.Shell.Id)
        {
            Command = "workbench.view.output",
            Tooltip = Localizer.Format("msg.build.buildFinishedTooltip", "{0}, {1}. Click to show the build output.", counts, TimeSpan.FromMilliseconds(result.ElapsedMilliseconds).ToString("mm\\:ss\\.f", CultureInfo.CurrentCulture)),
            AccessibleName = $"{outcome}: {counts}",
        });
        if (!result.Succeeded && !result.Canceled && result.Errors > 0)
        {
            Layout.ShowToolWindow(ErrorListViewModel.ToolWindowId, focus: false);
        }
    }

    // ------------------------------------------------------------------ run

    /// <summary>
    /// Builds the startup project, then starts it with its launch profile (Ctrl+F5). With <paramref name="hotReload"/>,
    /// or the <c>run.hotReload</c> setting, it runs under <c>dotnet watch</c> (M15b).
    /// </summary>
    public async Task StartWithoutDebuggingAsync(string? argument = null, bool hotReload = false)
    {
        if (BeginLaunch(argument, debug: false) is not { } launch)
        {
            return;
        }

        using (launch)
        {
            await StartWithoutDebuggingAsync(argument, hotReload, launch).ConfigureAwait(true);
        }
    }

    private async Task StartWithoutDebuggingAsync(string? argument, bool hotReload, Launch launch)
    {
        var hotReloadSetting = Workbench.Settings.GetBoolean(HotReloadSetting, false);
        if (argument is null && !hotReload && !hotReloadSetting && await StartFolderLaunchAsync(debug: false).ConfigureAwait(true))
        {
            return; // a folder's launch configuration (ADR 0033)
        }

        if (argument is null && !hotReload && Runs.MultipleStartup)
        {
            await StartStartupProjectsAsync(debug: false).ConfigureAwait(true);
            return;
        }

        var project = argument is not null ? Path.GetFullPath(argument) : Runs.StartupProject;
        if (project is null)
        {
            Workbench.Notifications.Warning(Solutions.IsOpen
                ? Localizer.Get("msg.build.thereIsNoStartupProject", "There is no startup project: the solution has no executable project. Set one with 'Set as Startup Project'.")
                : Localizer.Get("msg.build.openASolutionToRunIt", "Open a solution to run it."));
            return;
        }

        // Hot Reload needs .NET 6 (M33): asked for, it says why not; on by the setting, the program runs without it.
        string? withoutHotReload = null;
        if ((hotReload || hotReloadSetting) && HotReloadUnsupportedReason(project) is { } reason)
        {
            if (hotReload)
            {
                Workbench.Notifications.Warning(Localizer.Format("msg.build.startWithoutDebuggingRunsItWithoutHotReload", "{0} Start Without Debugging (Ctrl+F5) runs it without Hot Reload.", reason));
                return;
            }

            hotReloadSetting = false;
            withoutHotReload = reason + " It runs without Hot Reload.";
        }

        hotReload |= hotReloadSetting;

        if (Remote is null && IsMobileProject(project))
        {
            // A .NET MAUI or mobile app (M20a): the platform SDK's Run target builds, deploys and starts it on its device.
            await StartOnDeviceAsync(project, debug: false, hotReload).ConfigureAwait(true);
            return;
        }

        if (WarnIfWindowsOnly(project))
        {
            return; // a WinForms, WPF or WinUI app off Windows (M40a, M44), with or without Hot Reload
        }

        if (!hotReload && await TryStartPackagedAppAsync(project, debug: false).ConfigureAwait(true))
        {
            return; // a packaged WinUI 3 app (M44): registered, then started by Windows
        }

        if (!await BuildBeforeRunAsync(project).ConfigureAwait(true) || launch.IsCanceled)
        {
            if (!launch.IsCanceled && Builds.LastBuild is { Result: { Canceled: false, Errors: > 0 } })
            {
                StatusBar.ShowMessage(Localizer.Get("msg.build.theBuildFailedSoTheProgram", "The build failed, so the program was not started."), TimeSpan.FromSeconds(6));
            }

            return;
        }

        DevCertificateCheck = OfferDevCertificateAsync(project);
        try
        {
            if (Remote is { } remote)
            {
                // A remote window (M21): the program runs there, in a terminal (TODO(issue): Hot Reload remotely, M21b).
                var (remoteInfo, remoteProfiles, _) = await Runs.GetProfilesAsync(project, CancellationToken.None).ConfigureAwait(true);
                await StartRemoteAsync(remote, project, remoteInfo, Runs.ResolveProfile(project, remoteProfiles), debug: false).ConfigureAwait(true);
                return;
            }

            if (IsAspireHost(project))
            {
                // An Aspire AppHost runs its projects through this IDE (ADR 0043).
                await StartAspireAsync(project, debug: false).ConfigureAwait(true);
                return;
            }

            if (!hotReload)
            {
                var (info, profiles, _) = await Runs.GetProfilesAsync(project, CancellationToken.None).ConfigureAwait(true);
                if (Runs.ResolveProfile(project, profiles) is { } profile && IsContainerProfile(profile))
                {
                    // The "Container (Dockerfile)" profile (ADR 0042).
                    await StartInContainerAsync(project, info, profile, debug: false).ConfigureAwait(true);
                    return;
                }
            }

            var console = Workbench.Settings.GetString(RunConsoleSetting, DefaultRunConsole);
            if (console == "integratedTerminal" && Runs.IsExecutable(project))
            {
                if (!hotReload)
                {
                    await RunInTerminalAsync(project).ConfigureAwait(true);
                    return;
                }

                if (!launch.IsCanceled && await RunHotReloadInTerminalAsync(project).ConfigureAwait(true))
                {
                    return; // dotnet watch in the terminal, its messages relayed (without the startup hook: the Output window)
                }
            }

            if (launch.IsCanceled)
            {
                return;
            }

            var program = await Runs.StartAsync(project, RunsInConsoleWindow, CancellationToken.None, hotReload).ConfigureAwait(true);
            if (withoutHotReload is not null)
            {
                program.Channel?.AppendLine(withoutHotReload);
            }

            OnHotReloadStarted(program);
            if (program.Channel is { } channel)
            {
                Workbench.Output.Show(channel);
            }
        }
        catch (RunNotStartedException)
        {
            // Said already, with what to do (.NET to install in WSL).
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.build.couldNotStart", "Could not start {0}: {1}", Path.GetFileNameWithoutExtension(project), ex.Message));
        }
    }

    /// <summary>Stops the running programs without waiting for them to end (a process tree's end can take seconds).</summary>
    public void StopRunning() => Runs.StopAll();

    /// <summary>
    /// Stops the running programs, and a Start still building or starting one; completes once they are ended, without
    /// blocking the UI thread.
    /// </summary>
    public Task StopRunningAsync()
    {
        CancelLaunch();
        return Runs.StopAllAsync();
    }

    // ------------------------------------------------------------------ launching

    private Launch? _launch;

    /// <summary>
    /// A Start (F5, Ctrl+F5, Hot Reload) from the click until its program runs or its debug session starts: saving, the
    /// build, reading the launch profile. Meanwhile the toolbar shows Stop, which cancels it, and what it's doing.
    /// </summary>
    private sealed class Launch(ShellHost shell, string status, bool debug) : IDisposable
    {
        private readonly CancellationTokenSource _cancel = new();

        /// <summary>F5 (true) or Ctrl+F5: how to start again what couldn't start yet (.NET installed in WSL).</summary>
        public bool Debug { get; } = debug;

        /// <summary>What the toolbar says while it isn't building: "Starting App…".</summary>
        public string Status { get; } = status;

        /// <summary>Step Into New Instance (#547): the program stops at its entry point.</summary>
        public bool StopAtEntry { get; set; }

        public bool IsCanceled => _cancel.IsCancellationRequested;

        public void Cancel() => _cancel.Cancel();

        public void Dispose()
        {
            shell.EndLaunch(this);
            _cancel.Dispose();
        }
    }

    /// <summary>A Start is building or starting its program (Stop cancels it).</summary>
    public bool IsLaunching => _launch is not null;

    /// <summary>Starts a launch, or null (with a message) while another one is under way.</summary>
    private Launch? BeginLaunch(string? argument, bool debug)
    {
        if (_launch is not null)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.build.alreadyStarting", "A program is already starting: Stop (Shift+F5) cancels it."), TimeSpan.FromSeconds(4));
            return null;
        }

        var project = argument is not null ? Path.GetFullPath(argument) : Runs.StartupProject;
        var name = project is not null && (argument is not null || !Runs.MultipleStartup) ? Path.GetFileNameWithoutExtension(project) : null;
        var status = name is null ? Localizer.Get("msg.build.launchStarting", "Starting…") : Localizer.Format("msg.build.launchStartingProject", "Starting {0}…", name);
        var launch = new Launch(this, status, debug);
        Volatile.Write(ref _launch, launch);
        Workbench.Context.Set("programStarting", true);
        Toolbar?.SetLaunching(status);
        return launch;
    }

    private void EndLaunch(Launch launch)
    {
        if (Interlocked.CompareExchange(ref _launch, null, launch) != launch)
        {
            return;
        }

        Workbench.Context.Set("programStarting", false);
        Toolbar?.SetLaunching(null);
        UpdateRunState(); // the program or debug session it started, read now: their own updates are posted
        if (launch.IsCanceled)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.build.startCancelled", "Start cancelled."), TimeSpan.FromSeconds(4));
        }
    }

    /// <summary>Stop during a Start: its build is cancelled, and its program doesn't start.</summary>
    private void CancelLaunch()
    {
        if (_launch is not { IsCanceled: false } launch)
        {
            return;
        }

        launch.Cancel();
        Builds.Cancel();
        Toolbar?.SetLaunching(Localizer.Get("msg.build.launchCancelling", "Cancelling…"));
    }

    /// <summary>Select Startup Project: the solution's projects, then its sets of startup projects (ADR 0110).</summary>
    public async Task SelectStartupProjectAsync()
    {
        if (Solutions.Solution is not { } solution)
        {
            return;
        }

        var current = ToolbarStartupChoice();
        var items = solution.Projects
            .Select(p => new QuickPickItem(p.Name)
            {
                Tag = p.Path,
                Detail = !Runs.MultipleStartup && SolutionService.PathComparer.Equals(p.Path, current) ? Localizer.Get("msg.build.startupProject", "startup project") : Runs.IsExecutable(p.Path) ? null : Localizer.Get("msg.build.notExecutable", "not executable"),
            })
            .Concat(LaunchSetChoices().Select(c => new QuickPickItem(c.Name)
            {
                Tag = c.Path,
                Detail = c.Path == current ? Localizer.Get("msg.launchSets.startupProjectsActive", "startup projects, active") : Localizer.Get("msg.launchSets.startupProjects", "startup projects"),
            }))
            .ToList();
        var active = Math.Max(0, items.FindIndex(i => (string)i.Tag! == current));
        if (await Palette.ShowAsync(items, Localizer.Get("msg.build.selectTheStartupProject", "Select the startup project"), active).ConfigureAwait(true) is { Tag: string picked })
        {
            SelectToolbarStartup(picked);
        }
    }

    public void SetStartupProject(string? project)
    {
        Runs.SetStartupProject(project);
        SaveEditorSession();
    }

    /// <summary>Picks the launch profile of the startup project (or of <paramref name="argument"/>).</summary>
    public async Task SelectLaunchProfileAsync(string? argument = null)
    {
        if ((argument is not null ? Path.GetFullPath(argument) : Runs.StartupProject) is not { } project)
        {
            return;
        }

        IReadOnlyList<LaunchProfile> profiles;
        try
        {
            (_, profiles, var error) = await Runs.GetProfilesAsync(project, CancellationToken.None).ConfigureAwait(true);
            if (error is not null)
            {
                Workbench.Notifications.Warning(Localizer.Format("msg.build.theLaunchSettingsCouldNotBeRead", "The launch settings could not be read: {0}", error));
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException)
        {
            Workbench.Notifications.Error(ex.Message);
            return;
        }

        if (profiles.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.build.hasNoLaunchProfilesPropertiesLaunchsettings", "{0} has no launch profiles (Properties/launchSettings.json).", Path.GetFileNameWithoutExtension(project)), TimeSpan.FromSeconds(6));
            return;
        }

        var current = Runs.ResolveProfile(project, profiles)?.Name;
        var items = profiles
            .Select(p => new QuickPickItem(p.Name)
            {
                Tag = p.Name,
                Detail = p.IsRunnable ? p.CommandLineArgs : Localizer.Format("msg.build.profilesCantRunInCodalus", "'{0}' profiles can't run in Codalus IDE", p.CommandName),
            })
            .ToList();
        var active = Math.Max(0, items.FindIndex(i => (string)i.Tag! == current));
        if (await Palette.ShowAsync(items, Localizer.Format("msg.build.selectTheLaunchProfileOf", "Select the launch profile of {0}", Path.GetFileNameWithoutExtension(project)), active).ConfigureAwait(true) is { Tag: string picked })
        {
            Runs.SetProfile(project, picked);
            SaveEditorSession();
        }
    }

    private void UpdateRunState()
    {
        var running = Runs.Running;
        Workbench.Context.Set("programRunning", running.Count > 0);
        var startup = Runs.StartupProject;
        Workbench.Context.Set("hasStartupProject", startup is not null);
        Workbench.Context.Set("hotReloadSupported", HotReloadUnsupportedReason(startup) is null);
        UpdateToolbarHotReload();
        Toolbar?.SetDebugState(Debugger?.State is { } debug && debug != Codalus.Workbench.Debugging.DebugState.Idle, Debugger?.State == Codalus.Workbench.Debugging.DebugState.Stopped, running.Count > 0);
        UpdateToolbarStartup();
        Explorer.SetStartupProject(startup);
        // The startup project and its profile are in the toolbar (M29); the status bar shows a running program.
        if (startup is null || Solutions.Solution is not { Trusted: true } || running.Count == 0)
        {
            Workbench.StatusBar.Remove(StartupStatusItem);
            return;
        }

        var name = Path.GetFileNameWithoutExtension(startup);
        var profile = Runs.ChosenProfile(startup);
        var label = Runs.MultipleStartup ? Runs.ActiveLaunchSet?.Name ?? MultipleStartupProjectsLabel : profile is null ? name : $"{name}: {profile}";
        var text = running.Count > 0 ? "$(stop) " + Localizer.Format("msg.build.startupRunning", "{0} (running)", label) : $"$(play) {label}";
        Workbench.StatusBar.Set(new StatusBarItem(StartupStatusItem, text, StatusBarAlignment.Left, 48, ContributionSource.Shell.Id)
        {
            Command = running.Count > 0 ? "run.stop" : "run.selectLaunchProfile",
            Tooltip = running.Count > 0
                ? Localizer.Get("msg.build.clickToStopTheProgram", "Click to stop the program (Shift+F5)")
                : Localizer.Get("msg.build.startupProjectAndLaunchProfile", "Startup project and launch profile (click to change the profile; Ctrl+F5 runs it)"),
            AccessibleName = running.Count > 0 ? Localizer.Format("msg.build.startupIsRunning", "{0} is running", label) : Localizer.Format("msg.build.startupProjectLabel", "Startup project {0}", label),
        });
    }
}
