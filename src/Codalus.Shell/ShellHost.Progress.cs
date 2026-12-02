using System.Globalization;
using Codalus.Projects.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Notifications;

namespace Codalus.Shell;

/// <summary>
/// Running tasks in the status bar (M22a, the maintainer's request of 2026-10-13): the newest task's text where the
/// "Ready" message is ("Loading project 29 of 96: …"), a progress bar (indeterminate when the task can't say how far
/// it is), a cancel button when it can be cancelled, and the list of all running tasks. The IDE's own tasks (loading
/// projects, restoring packages, building) and plugins' (<c>IWindow.WithProgressAsync</c>) share it.
/// </summary>
public sealed partial class ShellHost
{
    public const string ShowTasksCommand = "workbench.showRunningTasks";

    private ProgressTask? _loadTask;
    private ProgressTask? _restoreTask;
    private ProgressTask? _buildTask;

    private void InitializeProgress()
    {
        Workbench.Progress.Changed += (_, _) => Ui.Post(UpdateProgressStatus);
        Workbench.Commands.Register(
            new CommandDescriptor(ShowTasksCommand, "Show Running Tasks", ContributionSource.Shell) { Category = "View" },
            async (_, _) =>
            {
                await Ui.RunAsync(ShowRunningTasksAsync).ConfigureAwait(false);
                return null;
            });
        StatusBar.CancelProgressCommand = new RelayCommand(() => Workbench.Progress.Running.LastOrDefault(t => t.Cancellable)?.Cancel());
        StatusBar.ShowTasksCommand = new RelayCommand(() => _ = ShowRunningTasksAsync());

        // The IDE's own tasks.
        Solutions.ProgressChanged += (_, progress) => Ui.Post(() => OnLoadProgress(progress));
        Solutions.RestoreStateChanged += (_, _) => Ui.Post(OnRestoreProgress);
        Builds.Started += (_, request) => Ui.Post(() =>
        {
            _buildTask?.End();
            var what = request.Project is { } project ? Path.GetFileNameWithoutExtension(project) : Solutions.Solution?.Name ?? Localizer.Get("msg.progress.theSolution", "the solution");
            // The targets are BuildTargets' (lower case); this compared "Rebuild", "Clean" and "Publish", so every task said Building.
            var title = request.Target.ToLowerInvariant() switch
            {
                BuildTargets.Rebuild => Localizer.Format("msg.progress.rebuilding", "Rebuilding {0}", what),
                BuildTargets.Clean => Localizer.Format("msg.progress.cleaning", "Cleaning {0}", what),
                BuildTargets.Publish => Localizer.Format("msg.progress.publishing", "Publishing {0}", what),
                BuildTargets.Pack => Localizer.Format("msg.progress.packing", "Packing {0}", what),
                _ => Localizer.Format("msg.progress.building", "Building {0}", what),
            };
            _buildTask = Workbench.Progress.Begin(title, "Build", () => Builds.Cancel());
        });
        Builds.Finished += (_, _) => Ui.Post(() =>
        {
            _buildTask?.End();
            _buildTask = null;
        });
    }

    private void OnLoadProgress(EvaluationProgressParams progress)
    {
        if (progress.Completed || progress.Total == 0)
        {
            _loadTask?.End();
            _loadTask = null;
            return;
        }

        _loadTask ??= Workbench.Progress.Begin(Localizer.Get("msg.progress.loadingProjects", "Loading projects"), "Solution");
        _loadTask.Report(
            progress.Current is { } current
                ? Localizer.Format("msg.progress.loadingProjectOfCurrent", "Loading project {0} of {1}: {2}", progress.Evaluated + 1, progress.Total, current)
                : Localizer.Format("msg.progress.loadingProjectOf", "Loading project {0} of {1}", progress.Evaluated + 1, progress.Total),
            100.0 * progress.Evaluated / progress.Total);
    }

    private void OnRestoreProgress()
    {
        if (Solutions.RestoreState == "running")
        {
            _restoreTask ??= Workbench.Progress.Begin(Localizer.Get("msg.progress.restoringPackages", "Restoring packages"), "NuGet");
        }
        else
        {
            _restoreTask?.End();
            _restoreTask = null;
        }
    }

    /// <summary>What a task says in the status bar: its message (which names what it's on), else its title.</summary>
    private static string Describe(ProgressTask task)
    {
        var text = task.Message is { Length: > 0 } message ? message : task.Title + "…";
        return task.IsCancellationRequested ? Localizer.Format("msg.progress.cancelling", "{0} (cancelling)", text) : text;
    }

    private void UpdateProgressStatus()
    {
        var running = Workbench.Progress.Running;
        if (running.Count == 0)
        {
            StatusBar.SetProgress(null, null, canCancel: false, tooltip: null);
            return;
        }

        var shown = running[^1];
        var text = running.Count > 1 ? Localizer.Format("msg.progress.andMore", "{0}  (+{1} more)", Describe(shown), running.Count - 1) : Describe(shown);
        var tooltip = string.Join('\n', running.Select(t => $"{t.Source}: {Describe(t)}"
            + (t.Percent is { } percent ? " (" + Math.Round(percent).ToString(CultureInfo.InvariantCulture) + "%)" : string.Empty)));
        StatusBar.SetProgress(text, shown.Percent, running.Any(t => t.Cancellable && !t.IsCancellationRequested), tooltip);
    }

    /// <summary>The running tasks in a quick pick; choosing a cancellable one cancels it.</summary>
    public async Task ShowRunningTasksAsync()
    {
        var running = Workbench.Progress.Running;
        if (running.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.progress.nothingIsRunning", "Nothing is running."), TimeSpan.FromSeconds(3));
            return;
        }

        var items = running.Select(t => new QuickPickItem(Describe(t))
        {
            Detail = t.Source
                + (t.Percent is { } percent ? " · " + Math.Round(percent).ToString(CultureInfo.InvariantCulture) + "%" : string.Empty)
                + (t.Cancellable && !t.IsCancellationRequested ? " · " + Localizer.Get("msg.progress.chooseToCancel", "choose to cancel") : string.Empty),
            Tag = t,
        }).ToList();
        if (await Palette.ShowAsync(items, Localizer.Get("msg.progress.runningTasks", "Running tasks")).ConfigureAwait(true) is { Tag: ProgressTask { Cancellable: true } task })
        {
            task.Cancel();
        }
    }
}
