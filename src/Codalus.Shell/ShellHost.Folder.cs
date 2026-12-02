using System.Globalization;
using Codalus.Projects.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Build;
using Codalus.Workbench.Projects;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Folder mode (M26a, ADR 0033): a folder opened without a solution. The build host keeps an in-memory solution of the
/// projects loaded from it; <c>.codalus/tasks.json</c> and <c>.codalus/launch.json</c> hold its build tasks and launch
/// configurations, which Build, Start and Start Without Debugging use.
/// </summary>
public sealed partial class ShellHost
{
    private string? _launchConfiguration;

    /// <summary>A folder is open without a solution.</summary>
    public bool IsFolderMode => Solutions.Solution?.IsFolder == true;

    private Workbench.Output.OutputChannel TasksLog => Workbench.Output.GetOrCreate("codalus.tasks", "Tasks");

    /// <summary>
    /// File → Open Folder: the folder becomes the workspace, as it is on disk, even when it has a solution file. Asks for
    /// one when <paramref name="folder"/> is null, and whether to trust it the first time.
    /// </summary>
    public async Task OpenFolderWorkspaceAsync(string? folder)
    {
        folder ??= Window is { } window ? await window.PickFolderAsync(Localizer.Get("msg.folder.openFolder", "Open Folder")).ConfigureAwait(true) : null;
        if (folder is null)
        {
            return;
        }

        _openRequests++; // File → Open Folder: the last-solution startup and the start window stay away (M56)
        var remote = IsRemotePath(folder);
        folder = Path.TrimEndingDirectorySeparator(remote ? Path.GetFullPath(folder) : Codalus.Platform.RealPath.Resolve(Path.GetFullPath(folder)));
        if (!(remote ? await Codalus.Workbench.FileSystem.FileSystems.DirectoryExistsAsync(folder, CancellationToken.None).ConfigureAwait(true) : Directory.Exists(folder)))
        {
            Recent.Remove(folder);
            Workbench.Notifications.Error(Localizer.Format("msg.folder.doesntExist", "'{0}' doesn't exist.", RemoteDisplay(folder)));
            return;
        }

        var trusted = Trust.IsTrusted(folder);
        if (!trusted)
        {
            var trustAndOpen = Localizer.Get("msg.folder.trustAndOpen", "Trust and Open");
            var openWithoutTrusting = Localizer.Get("msg.folder.openWithoutTrusting", "Open Without Trusting");
            var choice = await Dialogs.ShowAsync(new DialogRequest(
                Localizer.Get("msg.folder.doYouTrustTheAuthors", "Do you trust the authors of this folder?"),
                Localizer.Format("msg.folder.trustExplanation", "Projects you load from a folder run code: MSBuild evaluates their project files and imports, and restore runs NuGet package targets. Its tasks run commands.\n\n{0}\n\nTrust it to load and build its projects and run its tasks. Without trust, you can browse and edit its files.", RemoteDisplay(folder)),
                [trustAndOpen, openWithoutTrusting, Localizer.Get("msg.folder.cancel", "Cancel")])).ConfigureAwait(true);
            if (choice.Button != trustAndOpen && choice.Button != openWithoutTrusting)
            {
                return;
            }

            trusted = choice.Button == trustAndOpen;
            if (trusted)
            {
                Trust.Trust(folder);
            }
        }

        _structureReported = false;
        _evaluationReported = false;
        _designTimeReported = false;
        if (Solutions.IsOpen && !await CloseSolutionAsync().ConfigureAwait(true))
        {
            return; // the save-changes dialog was cancelled: the open solution stays
        }

        try
        {
            StatusBar.ShowMessage(Localizer.Format("msg.folder.opening", "Opening {0}…", Path.GetFileName(folder)));
            var stateKey = new SolutionStateKey(folder, IsFolder: true);
            if (!remote)
            {
                OpenCodeSearchIndex(stateKey); // searches before the projects load (M47)
            }

            var session = remote ? null : await ReadSolutionSessionAsync(stateKey).ConfigureAwait(true);
            ApplySolutionViewState(session);
            var solution = await Solutions.OpenAsync(folder, trusted, Workbench.Settings.GetBoolean(RestoreOnOpenSetting, true), CancellationToken.None, session?.Configuration, session?.Platform, session?.ActiveFrameworks).ConfigureAwait(true);
            StatusBar.ClearMessage();
            _launchConfiguration = null;
            Explorer.SetFolderView(solution.Projects.Length == 0);
            Layout.ShowToolWindow(SolutionExplorerViewModel.ToolWindowId, focus: false);
            if (remote)
            {
                OnRemoteWorkspaceOpened(folder);
            }
            else
            {
                Recent.Add(folder);
                _ = OfferDevContainerAsync(folder);
                Workbench.Settings.SetWorkspaceFile(Path.Combine(folder, ".codalus", "settings.json"));
                await RestoreSolutionStateAsync(stateKey, session).ConfigureAwait(true);
                await OpenRepositoryAsync(folder).ConfigureAwait(true);
            }

            UpdateRunState();
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException or System.ComponentModel.Win32Exception)
        {
            StatusBar.ClearMessage();
            BuildHostLog.AppendLine($"[open] {folder}: {ex}");
            ReportError(Localizer.Format("msg.folder.couldNotOpen", "Could not open {0}: {1}", Path.GetFileName(folder), ex.Message), BuildHostLog);
        }
    }

    // ------------------------------------------------------------------ projects of the folder

    /// <summary>Loads projects into the folder's in-memory solution (with <paramref name="replace"/>, only them).</summary>
    public async Task LoadFolderProjectsAsync(IReadOnlyList<string> projects, bool replace = false)
    {
        if (Solutions.Solution is not { IsFolder: true } solution)
        {
            return;
        }

        var wanted = replace ? projects : [.. solution.Projects.Select(p => p.Path).Concat(projects).Distinct(SolutionService.PathComparer)];
        try
        {
            await ProjectItems.SetFolderProjectsAsync(wanted, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is JsonRpcRemoteException or InvalidOperationException or JsonRpcConnectionLostException)
        {
            Workbench.Notifications.Error(ex.Message);
        }
    }

    /// <summary>Load All Projects: every project file under the folder, as one in-memory solution; shows the solution view.</summary>
    public async Task LoadAllFolderProjectsAsync()
    {
        if (!IsFolderMode)
        {
            return;
        }

        var projects = await ProjectItems.DiscoverProjectsAsync(CancellationToken.None).ConfigureAwait(true);
        if (projects.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.folder.theFolderHasNoProjectFiles", "The folder has no project files."), TimeSpan.FromSeconds(4));
            return;
        }

        await LoadFolderProjectsAsync(projects, replace: true).ConfigureAwait(true);
        Explorer.SetFolderView(false);
    }

    /// <summary>Load Project (the selected project file of the folder view).</summary>
    public Task LoadSelectedFolderProjectAsync() =>
        Explorer.Selected?.Node is { Path: { } path } && SolutionTree.IsProjectFile(path) ? LoadFolderProjectsAsync([path]) : Task.CompletedTask;

    /// <summary>Unload Project from the folder's solution (the project file stays).</summary>
    public async Task UnloadSelectedFolderProjectAsync()
    {
        if (Solutions.Solution is { IsFolder: true } solution && Explorer.Selected?.Node is { Path: { } path } && solution.Projects.Any(p => SolutionService.PathComparer.Equals(p.Path, path)))
        {
            await LoadFolderProjectsAsync([.. solution.Projects.Select(p => p.Path).Where(p => !SolutionService.PathComparer.Equals(p, path))], replace: true).ConfigureAwait(true);
        }
    }

    /// <summary>Open Project: the selected project file on its own (leaving the folder).</summary>
    public Task OpenSelectedProjectAsync() =>
        Explorer.Selected?.Node is { Path: { } path } && SolutionTree.IsProjectFile(path) ? OpenSolutionAsync(path) : Task.CompletedTask;

    // ------------------------------------------------------------------ tasks

    private FolderVariables Variables()
    {
        var editor = ActiveEditor?.Controller?.Editor;
        return new FolderVariables(Solutions.Solution?.Directory ?? Environment.CurrentDirectory, ActiveEditor?.Model.Path, editor?.TextArea.Caret.Line, editor?.SelectedText);
    }

    /// <summary>The workspace's tasks (folder mode, and any solution with a <c>.codalus/tasks.json</c>).</summary>
    public IReadOnlyList<FolderTask> Tasks()
    {
        if (Solutions.Solution is not { } solution)
        {
            return [];
        }

        var (tasks, error) = FolderConfiguration.ReadTasks(solution.Directory);
        if (error is not null)
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.folder.tasksJsonCantBeRead", "tasks.json can't be read: {0}", error));
        }

        return tasks;
    }

    /// <summary>Run Task: picks one of the workspace's tasks (or runs the one named) with its output in Output → Tasks.</summary>
    public async Task<int?> RunTaskAsync(string? label = null)
    {
        if (!RequireTrustedSolution(Localizer.Get("msg.folder.tasksFeature", "Tasks")))
        {
            return null;
        }

        var tasks = Tasks();
        var task = label is not null ? tasks.FirstOrDefault(t => t.Label == label) : null;
        if (task is null && label is null)
        {
            if (tasks.Count == 0)
            {
                var configureTasks = Localizer.Get("msg.folder.configureTasks", "Configure Tasks");
                var notification = Workbench.Notifications.Info(Localizer.Get("msg.folder.thisWorkspaceHasNoTasks", "This workspace has no tasks."), configureTasks);
                if (await notification.Result.ConfigureAwait(true) == configureTasks)
                {
                    await ConfigureTasksAsync().ConfigureAwait(true);
                }

                return null;
            }

            var items = tasks.Select(t => new QuickPickItem(t.Label) { Detail = $"{t.Command} {string.Join(' ', t.Args)}".Trim() + (t.Group is { } group ? $" · {group}" : string.Empty), Tag = t }).ToList();
            task = (await Palette.ShowAsync(items, Localizer.Get("msg.folder.selectTheTaskToRun", "Select the task to run")).ConfigureAwait(true))?.Tag as FolderTask;
        }

        if (task is null)
        {
            if (label is not null)
            {
                Workbench.Notifications.Warning(Localizer.Format("msg.folder.thereIsNoTaskInTasks", "There is no task '{0}' in tasks.json.", label));
            }

            return null;
        }

        Workbench.Output.Show(TasksLog);
        try
        {
            var exitCode = await FolderConfiguration.RunTaskAsync(task, Variables(), TasksLog, CancellationToken.None).ConfigureAwait(true);
            StatusBar.ShowMessage(
                exitCode == 0
                    ? Localizer.Format("msg.folder.taskSucceeded", "The task '{0}' succeeded.", task.Label)
                    : Localizer.Format("msg.folder.taskFailed", "The task '{0}' failed (exit code {1}).", task.Label, exitCode.ToString(CultureInfo.InvariantCulture)),
                TimeSpan.FromSeconds(6));
            return exitCode;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.folder.couldNotRunTheTask", "Could not run the task '{0}': {1}", task.Label, ex.Message));
            return null;
        }
    }

    public Task ConfigureTasksAsync() => ConfigureAsync(FolderConfiguration.TasksPath, FolderConfiguration.TasksTemplate);

    public Task ConfigureLaunchAsync() => ConfigureAsync(FolderConfiguration.LaunchPath, FolderConfiguration.LaunchTemplate);

    private async Task ConfigureAsync(Func<string, string> file, string template)
    {
        if (Solutions.Solution is not { } solution)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.folder.openAFolderOrASolution", "Open a folder or a solution first."), TimeSpan.FromSeconds(4));
            return;
        }

        // The watcher leaves .codalus out: its folder, and the workspace folder that may have it new, are listed again.
        var path = file(solution.Directory);
        await OpenTextFileAsync(path, template).ConfigureAwait(true);
        Explorer.OnFilesChanged([solution.Directory, Path.GetDirectoryName(path)!]);
    }

    /// <summary>
    /// Build in folder mode (ADR 0033): the default build task when tasks.json has one (true or false for its outcome),
    /// else null (the loaded projects are built).
    /// </summary>
    private async Task<bool?> FolderBuildTaskAsync(string target)
    {
        if (!IsFolderMode || target != BuildTargets.Build || Tasks().FirstOrDefault(t => t.Group == "build" && t.IsDefault) is not { } task)
        {
            return null;
        }

        return await RunTaskAsync(task.Label).ConfigureAwait(true) == 0;
    }

    // ------------------------------------------------------------------ launch configurations

    /// <summary>The workspace's launch configurations (<c>.codalus/launch.json</c>).</summary>
    public IReadOnlyList<LaunchConfiguration> LaunchConfigurations() =>
        Solutions.Solution is { } solution ? FolderConfiguration.ReadLaunch(solution.Directory).Configurations : [];

    /// <summary>The launch configuration Start uses in folder mode: the chosen one, else the first.</summary>
    public LaunchConfiguration? CurrentLaunchConfiguration => IsFolderMode ? CurrentOf(LaunchConfigurations()) : null;

    /// <summary>The chosen one of <paramref name="configurations"/>, else the first.</summary>
    private LaunchConfiguration? CurrentOf(IReadOnlyList<LaunchConfiguration> configurations) =>
        configurations.FirstOrDefault(c => c.Name == _launchConfiguration) ?? (configurations.Count > 0 ? configurations[0] : null);

    public void SelectLaunchConfiguration(string name)
    {
        _launchConfiguration = name;
        UpdateRunState();
    }

    /// <summary>
    /// Start (or Start Without Debugging) in folder mode: the launch configuration's pre-launch task, then its project or
    /// program. Returns false when no launch configuration applies (the startup project runs as usual).
    /// </summary>
    private async Task<bool> StartFolderLaunchAsync(bool debug)
    {
        if (CurrentLaunchConfiguration is not { } configuration)
        {
            return false;
        }

        if (!RequireTrustedSolution(Localizer.Get("msg.folder.launchConfigurationsFeature", "Launch configurations")))
        {
            return true;
        }

        var variables = Variables();
        string Expand(string text) => FolderConfiguration.Expand(text, variables);
        if (configuration.PreLaunchTask is { } preLaunch && await RunTaskAsync(preLaunch).ConfigureAwait(true) != 0)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.folder.thePreLaunchTaskFailedSo", "The pre-launch task '{0}' failed, so '{1}' did not start.", preLaunch, configuration.Name), TimeSpan.FromSeconds(6));
            return true;
        }

        if (!configuration.IsBuiltIn)
        {
            await StartContributedDebuggerAsync(configuration, debug, variables).ConfigureAwait(true);
            return true;
        }

        LaunchPlan plan;
        string key;
        try
        {
            if (configuration.Type == "project")
            {
                key = Path.GetFullPath(Expand(configuration.Project!));
                if (configuration.PreLaunchTask is null && !await BuildAsync(BuildTargets.Build, key).ConfigureAwait(true))
                {
                    return true;
                }

                (plan, _, _) = await Runs.LaunchPlanAsync(key, CancellationToken.None).ConfigureAwait(true);
            }
            else
            {
                key = Path.GetFullPath(Expand(configuration.Program!), variables.WorkspaceFolder);
                plan = key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    ? new LaunchPlan(Runs.DotnetRoot is { } root ? Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet") : "dotnet", Quote(key), Path.GetDirectoryName(key)!, new Dictionary<string, string>(), null)
                    : new LaunchPlan(key, string.Empty, Path.GetDirectoryName(key)!, new Dictionary<string, string>(), null);
            }

            var environment = new Dictionary<string, string>(plan.Environment, StringComparer.Ordinal);
            foreach (var (name, value) in configuration.Env)
            {
                environment[name] = Expand(value);
            }

            var arguments = string.Join(' ', configuration.Args.Select(a => Quote(Expand(a))));
            plan = plan with
            {
                Arguments = (plan.Arguments + " " + arguments).Trim(),
                WorkingDirectory = configuration.Cwd is { Length: > 0 } cwd ? Path.GetFullPath(Expand(cwd), variables.WorkspaceFolder) : plan.WorkingDirectory,
                Environment = environment,
            };

            if (debug)
            {
                ClearDebugLogForNewSession();
                DebugLog.AppendLine($"> {plan.FileName} {plan.Arguments}   (launch configuration '{configuration.Name}')".TrimEnd());
                Debugger.JustMyCode = Workbench.Settings.GetBoolean(JustMyCodeSetting, true);
                Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
                await Debugger.LaunchAsync(plan, CancellationToken.None).ConfigureAwait(true);
            }
            else
            {
                var program = Runs.StartPlan(key, configuration.Name, plan);
                if (program.Channel is { } channel)
                {
                    Workbench.Output.Show(channel);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.folder.couldNotStart", "Could not start '{0}': {1}", configuration.Name, ex.Message));
        }

        return true;
    }

    /// <summary>
    /// A launch configuration of a plugin's debugger (API 1.0, M22a): its adapter starts, and the configuration (its
    /// variables expanded; <c>noDebug</c> for Start Without Debugging, as DAP has it) is its <c>launch</c> request.
    /// </summary>
    private async Task StartContributedDebuggerAsync(LaunchConfiguration configuration, bool debug, FolderVariables variables)
    {
        if (Plugins.Debuggers.FirstOrDefault(d => d.Type == configuration.Type) is not { } debugger)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.folder.noDebuggerHandles", "No debugger handles '{0}' (the launch configuration '{1}'). A plugin that contributes one is needed.", configuration.Type, configuration.Name));
            return;
        }

        var launch = FolderConfiguration.ExpandJson(configuration.Raw!.Value, variables);
        if (!debug)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(launch.GetRawText())!.AsObject();
            node["noDebug"] = true;
            using var document = System.Text.Json.JsonDocument.Parse(node.ToJsonString());
            launch = document.RootElement.Clone();
        }

        var (program, arguments) = debugger.Start();
        ClearDebugLogForNewSession();
        DebugLog.AppendLine($"> {debugger.Label}: {configuration.Name}   ({program} {string.Join(' ', arguments)})".TrimEnd());
        Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
        try
        {
            await Debugger.LaunchAdapterAsync(configuration.Name, new Codalus.Debugging.DebugAdapterStartInfo(program, arguments, variables.WorkspaceFolder), launch, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or Codalus.Debugging.DapException or Codalus.Debugging.DapConnectionLostException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.folder.couldNotStart", "Could not start '{0}': {1}", configuration.Name, ex.Message));
        }
    }

    public async Task SelectLaunchConfigurationAsync()
    {
        var configurations = LaunchConfigurations();
        if (configurations.Count == 0)
        {
            var configureLaunch = Localizer.Get("msg.folder.configureLaunch", "Configure Launch");
            var notification = Workbench.Notifications.Info(Localizer.Get("msg.folder.thisWorkspaceHasNoLaunchConfigurations", "This workspace has no launch configurations."), configureLaunch);
            if (await notification.Result.ConfigureAwait(true) == configureLaunch)
            {
                await ConfigureLaunchAsync().ConfigureAwait(true);
            }

            return;
        }

        var current = CurrentLaunchConfiguration?.Name;
        var items = configurations.Select(c => new QuickPickItem(c.Name)
        {
            Detail = c.Type == "project" ? c.Project : c.IsBuiltIn ? c.Program : Plugins.Debuggers.FirstOrDefault(d => d.Type == c.Type)?.Label ?? Localizer.Format("msg.folder.noDebuggerInstalled", "{0} (no debugger installed)", c.Type),
            Tag = c.Name,
        }).ToList();
        var active = Math.Max(0, items.FindIndex(i => (string)i.Tag! == current));
        if (await Palette.ShowAsync(items, Localizer.Get("msg.folder.selectTheLaunchConfiguration", "Select the launch configuration"), active).ConfigureAwait(true) is { Tag: string picked })
        {
            SelectLaunchConfiguration(picked);
        }
    }

    /// <summary>A path whose folder is the workspace's (the playlists and other <c>.codalus/</c> state live there).</summary>
    private static string PlaylistAnchor(SolutionInfo solution) => solution.IsFolder ? Path.Combine(solution.Path, solution.Name + ".folder") : solution.Path;

    private static string Quote(string argument) => argument.Length == 0 || argument.Any(char.IsWhiteSpace) ? $"\"{argument}\"" : argument;
}
