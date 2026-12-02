using System.Globalization;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Git;
using Codalus.Workbench.Output;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>Git (ADR 0008): the repository of the open solution, the Changes view, diffs, branches, remotes and blame.</summary>
public sealed partial class ShellHost
{
    private const string BranchStatusItem = "codalus.git.branch";

    public GitService Git { get; private set; } = null!;

    public GitChangesViewModel GitChanges { get; private set; } = null!;

    /// <summary>Each file's state in Git for Solution Explorer's glyphs (#357), read while its setting is on.</summary>
    public GitFileStates GitFiles { get; private set; } = null!;

    GitService IEditorServices.Git => Git;

    public OutputChannel GitLog => Workbench.Output.GetOrCreate("codalus.git", "Git");

    private void InitializeGit()
    {
        Git = new GitService(watch: Options.WatchFiles);
        Git.Log += (_, line) => GitLog.AppendLine(line);
        Git.StatusChanged += (_, _) => Ui.Post(UpdateGitStatus);
        Git.SiblingStatusChanged += (_, _) => Ui.Post(UpdateGitStatus);
        Git.StatusChanged += (_, _) => Ui.Post(ReloadGitDiffs);
        Git.IndexChanged += (_, _) => Ui.Post(ReloadGitDiffs);
        Git.StatusChanged += (_, _) => Ui.Post(ScheduleGitRepositoryReload);
        Git.SiblingStatusChanged += (_, _) => Ui.Post(ScheduleGitRepositoryReload);

        // A build's outputs churn under bin/ (which is watched: scripts live there): a status read at most every 2 s while
        // it runs, and the one it put off when it ends.
        Git.IsBuilding = () => Builds.IsBuilding;
        Builds.Finished += (_, _) => Git.OnBuildEnded();
        GitFiles = new GitFileStates(Git) { Enabled = Workbench.Settings.GetBoolean(BuiltIns.ExplorerGlyphsSetting, true) };
        Workbench.Settings.Changed += (_, e) =>
        {
            if (e.Affects(BuiltIns.ExplorerGlyphsSetting))
            {
                GitFiles.Enabled = Workbench.Settings.GetBoolean(BuiltIns.ExplorerGlyphsSetting, true);
            }
        };
        Explorer.AttachGit(GitFiles);
        GitChanges = new GitChangesViewModel(Git, (path, staged) => OpenDiffAsync(path, staged), command => RunGitCommandAsync(command));
        GitChanges.OpenFile = OpenChangedFileAsync;
        GitChanges.RunWithArguments = RunOnGitChangeAsync;
        GitChanges.SwitchRepository = SwitchRepositoryAsync;
        GitChanges.ShowAllRepositories = ShowAllRepositoriesAsync;
        GitChanges.AddRepository = () => AddRepositoryAsync();
        GitChanges.RemoveRepository = RemoveRepositoryAsync;
        GitChanges.DropStash = stash => InRepositoryAsync(GitChanges.StashRepository(stash), () => DropStashAsync(stash.Name));
        GitBranches = new GitBranchPickerViewModel(Git)
        {
            AllRepositories = () => GitChanges.IsAllRepositories ? GitChanges.Services : null,
            Checkout = branch => GitBranches.IsCommon(branch)
                ? CheckoutCommonBranchAsync(branch.Name)
                : InRepositoryAsync(GitBranches.RepositoryOf(branch), () => CheckoutBranchAsync(branch.FullRef)),
            NewBranch = name => GitBranches.IsAllRepositories ? NewBranchInAllRepositoriesAsync(name) : NewBranchFromAsync(null, name),
            MenuFor = GitBranchMenu,
            ManageBranches = () =>
            {
                GitBranches.IsOpen = false;
                return ShowGitRepositoryAsync();
            },
            RunOnBranch = (command, branch) => GitBranchMenuItems(branch).Any(i => i.Command == command)
                ? GitBranches.IsCommon(branch)
                    ? RunOnCommonBranchAsync(command, branch)
                    : InRepositoryAsync(GitBranches.RepositoryOf(branch), () => RunAsync(command, [System.Text.Json.JsonSerializer.SerializeToElement(branch.FullRef, Docking.ShellJsonContext.Default.String)], GitBranchScope(branch)))
                : Task.CompletedTask,
        };
        GitBranches.ReadView = () => Workbench.Settings.GetString(BuiltIns.BranchPickerViewSetting, GitBranchPickerViewModel.ViewTree);
        GitBranches.SaveView = view => _ = SaveBranchPickerViewAsync(view);
        GitChanges.Branches = GitBranches;
        GitChanges.MenuFor = GitChangesMenu;
        GitChangesView.ReportError = ReportGitError;
        DiffView.ReportError = ReportGitError;
        MergeEditorView.ReportError = ReportGitError;
        UpdateGitStatus();
    }

    /// <summary>The branch drop-down's view, as its toggle left it: in the user's settings.</summary>
    private async Task SaveBranchPickerViewAsync(string view)
    {
        try
        {
            await Workbench.Settings.SetAsync(BuiltIns.BranchPickerViewSetting, view, Codalus.Workbench.Settings.SettingScope.User, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Workbench.Log.AppendLine($"[git] {BuiltIns.BranchPickerViewSetting} wasn't saved: {ex.Message}");
        }
    }

    private void ReportGitError(Exception ex)
    {
        GitLog.AppendLine("error: " + ex.Message);
        Workbench.Notifications.Error(Localizer.Format("msg.git.gitError", "Git: {0}", ex.Message));
    }

    /// <summary>Runs a Git action, reporting git's errors as notifications (never throws for them).</summary>
    private async Task GitActionAsync(Func<Task> action, string? progress = null)
    {
        if (Git.Root is null)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.git.theOpenSolutionIsNotIn", "The open solution is not in a git repository."), TimeSpan.FromSeconds(4));
            return;
        }

        try
        {
            if (progress is not null)
            {
                StatusBar.ShowMessage(progress);
            }

            await action().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GitException or InvalidOperationException or IOException)
        {
            ReportGitError(ex);
        }
        finally
        {
            if (progress is not null)
            {
                StatusBar.ClearMessage();
            }
        }
    }

    private Task RunGitCommandAsync(string command)
    {
        if (command.StartsWith("git.discard:", StringComparison.Ordinal))
        {
            var path = command["git.discard:".Length..];
            return InRepositoryAsync(Git.ServiceFor(path), () => DiscardChangesAsync(GitChangesViewModel.ArgumentsFor(path, "changes", [path])));
        }

        // The operation banner's Continue, Skip and Abort act in its repository (with all repositories shown, ADR 0085).
        if (command is "git.continue" or "git.skip" or "git.abort")
        {
            return InRepositoryAsync(GitChanges.OperationRepository, () => RunAsync(command, []));
        }

        if (command.StartsWith("git.mergeEditor:", StringComparison.Ordinal))
        {
            return OpenMergeEditorAsync(command["git.mergeEditor:".Length..]);
        }

        if (command.StartsWith("git.dropStash:", StringComparison.Ordinal))
        {
            return DropStashAsync(command["git.dropStash:".Length..]);
        }

        Run(command);
        return Task.CompletedTask;
    }

    /// <summary>Opens the repository of the solution in <paramref name="folder"/> (none: Git features stay hidden).</summary>
    private async Task OpenRepositoryAsync(string folder)
    {
        try
        {
            if (!await Git.OpenAsync(folder, _lifetime.Token).ConfigureAwait(true))
            {
                UpdateGitStatus();
            }
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
            // The shell closed meanwhile: its git stopped with it.
        }
        catch (GitException ex)
        {
            GitLog.AppendLine(ex.Message);
            UpdateGitStatus();
        }
    }

    private void UpdateGitStatus()
    {
        Workbench.Context.Set("gitRepository", Git.Status is not null);
        Workbench.Context.Set("gitMerging", Git.Status?.IsMerging ?? false);
        UpdateGitDepthStatus();
        UpdateActiveFileGitKeys();
        _ = UpdateHasRemoteAsync();
        if (Git.Status is not { } status)
        {
            Workbench.StatusBar.Remove(BranchStatusItem);
            return;
        }

        if (GitChanges.IsAllRepositories)
        {
            UpdateAllRepositoriesStatus();
            return;
        }

        var branch = status.Branch ?? Localizer.Get("msg.git.detachedBranch", "(detached)");
        var sync = status.Upstream is null ? string.Empty : $" ↑{status.Ahead.ToString(CultureInfo.InvariantCulture)} ↓{status.Behind.ToString(CultureInfo.InvariantCulture)}";
        var changes = status.Files.Count;
        Workbench.StatusBar.Set(new StatusBarItem(BranchStatusItem, $"$(branch) {branch}{sync}{(changes > 0 ? "  •" + changes.ToString(CultureInfo.InvariantCulture) : string.Empty)}", StatusBarAlignment.Right, 950, ContributionSource.Shell.Id)
        {
            Command = "git.switchBranch",
            Tooltip = status.Upstream is { } upstream
                ? Localizer.Format("msg.git.branchStatusTrackingTooltip", "Branch {0} (tracking {1}); {2} changed file(s). Click to switch branches.", branch, upstream, changes.ToString(CultureInfo.InvariantCulture))
                : Localizer.Format("msg.git.branchStatusNotPublishedTooltip", "Branch {0} (not published); {1} changed file(s). Click to switch branches.", branch, changes.ToString(CultureInfo.InvariantCulture)),
            AccessibleName = Localizer.Format("msg.git.branchStatusAccessibleName", "Git branch {0}, {1} changes", branch, changes.ToString(CultureInfo.InvariantCulture)),
        });
    }

    private string? _remotesReadFor;

    /// <summary>Whether the repository has a remote (B17, B18: the window's Publish to a Git Host… link), read once per repository and after Manage Remotes.</summary>
    private async Task UpdateHasRemoteAsync(bool force = false)
    {
        if (Git.Root is not { } root || (!force && _remotesReadFor == root))
        {
            return;
        }

        _remotesReadFor = root;
        try
        {
            GitChanges.HasRemote = (await Git.RemotesAsync().ConfigureAwait(true)).Count > 0;
        }
        catch (Exception ex) when (ex is GitException or InvalidOperationException or IOException)
        {
            GitLog.AppendLine("git remote failed: " + ex.Message);
        }
    }

    /// <summary>Publish to a Git Host…, then the window's link follows the remote it added (B18).</summary>
    public async Task PublishAndReadRemotesAsync()
    {
        await PublishAsync().ConfigureAwait(true);
        await UpdateHasRemoteAsync(force: true).ConfigureAwait(true);
    }

    // ------------------------------------------------------------------ diffs and files

    /// <summary>Compares two files side by side (<c>codalus diff</c>, diff tools such as Verify's).</summary>
    public async Task<DiffDocument> OpenFileDiffAsync(string left, string right)
    {
        if (Layout.FindDocument<DiffDocument>(DiffDocument.IdFor(left, right)) is not { } document)
        {
            document = NewDiffDocument(new DiffViewModel(left, right));
        }

        await document.ViewModel.LoadAsync().ConfigureAwait(true);
        Layout.OpenDocument(document, focus: true);
        return document;
    }

    /// <summary>Opens a file's diff: work tree against the index, or (<paramref name="staged"/>) the index against HEAD.</summary>
    public async Task<DiffDocument?> OpenDiffAsync(string path, bool staged)
    {
        if (Layout.FindDocument<DiffDocument>(DiffDocument.IdFor(path, staged)) is { } open)
        {
            Layout.OpenDocument(open, focus: true);
            await open.ViewModel.LoadAsync().ConfigureAwait(true);
            return open;
        }

        var document = NewDiffDocument(new DiffViewModel(Git.ServiceFor(path), path, staged));
        try
        {
            await document.ViewModel.LoadAsync().ConfigureAwait(true);
        }
        catch (GitException ex)
        {
            ReportGitError(ex);
            return null;
        }

        Layout.OpenDocument(document, focus: true);
        return document;
    }

    /// <summary>
    /// Opens a file from Git Changes at its first change, as its gutter shows them: against the index, or HEAD for a staged
    /// row. The file opened at its top, where the change may be off screen. A file with no change to show (untracked, or
    /// open in a designer) opens as it would anyway.
    /// </summary>
    public async Task OpenChangedFileAsync(string path, bool staged)
    {
        var baseline = BaselineAsync();
        if (await OpenFileAsync(path).ConfigureAwait(true) is not { } editor || await baseline.ConfigureAwait(true) is not { } old)
        {
            return;
        }

        var current = editor.Model.Text.CreateSnapshot(); // made a string off the UI thread, with the diff
        if (await Task.Run(() => LineDiff.FirstChangedLine(old, current.Text)).ConfigureAwait(true) is { } line)
        {
            editor.Navigate(new Codalus.LanguageServices.Protocol.Position(Math.Min(line, editor.Model.Text.LineCount) - 1, 0));
        }

        async Task<string?> BaselineAsync()
        {
            try
            {
                return await Git.ShowInRepositoryAsync(path, staged ? "HEAD" : ":").ConfigureAwait(false);
            }
            catch (GitException)
            {
                return null; // the file opens at its top
            }
        }
    }

    /// <summary>The active file's working-tree diff.</summary>
    public Task ShowActiveFileDiffAsync() =>
        ActiveEditor?.Model.Path is { } path ? GitActionAsync(() => OpenDiffAsync(path, staged: false)) : Task.CompletedTask;

    /// <summary>
    /// Discards a file's working-tree changes after asking (Git Changes, the diff's Discard All…). With
    /// <paramref name="unsavedEditsLost"/>, the question says the open document's unsaved edits go too: it is saved, then
    /// restored from the index (D45 question 15). True when it was discarded.
    /// </summary>
    public async Task<bool> DiscardAsync(string path, bool unsavedEditsLost = false)
    {
        var name = Path.GetFileName(path);
        var git = Git.ServiceFor(path);
        var untracked = git.Status?.Files.Any(f => f.IsUntracked && Codalus.Workbench.Projects.SolutionService.PathComparer.Equals(f.Path, path)) == true;
        var discard = Localizer.Get("msg.git.discard", "Discard");
        var cancel = Localizer.Get("msg.git.cancel", "Cancel");
        var choice = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Format("msg.git.discardChangesTo", "Discard changes to {0}?", name),
            untracked ? Localizer.Format("msg.git.notTrackedWillBeDeleted", "{0} is not tracked by git: it will be deleted.", name) : Localizer.Format("msg.git.unstagedChangesWillBeLost", "The changes to {0} that are not staged will be lost.", name),
            [discard, cancel])
        {
            DefaultButton = cancel,
            IsDanger = true,
            Details = unsavedEditsLost ? [new DetailLine(Localizer.Format("msg.git.unsavedEditsLostToo", "{0} also has unsaved edits, and they will be lost too.", name), "note")] : null,
        }).ConfigureAwait(true);
        if (choice.Button != discard)
        {
            return false;
        }

        var discarded = false;
        await GitActionAsync(async () =>
        {
            // From the diff, the open document is saved first (its edits are in the diff, and go with the rest).
            var model = unsavedEditsLost ? DiffServices.OpenDocument(path) : null;
            if (model is { IsModified: true } && !await SaveAsync(model).ConfigureAwait(true))
            {
                return;
            }

            await git.DiscardAsync([path]).ConfigureAwait(true);
            if (model is not null && File.Exists(path))
            {
                await model.ReloadAsync(CancellationToken.None).ConfigureAwait(true);
            }

            discarded = true;
        }).ConfigureAwait(true);
        return discarded;
    }

    public Task ToggleBlameAsync() => ActiveEditor?.Controller is { } controller ? controller.ToggleBlameAsync() : Task.CompletedTask;

    public Task StageActiveFileAsync() =>
        ActiveEditor?.Model.Path is { } path ? GitActionAsync(async () =>
        {
            await SaveActiveDocumentAsync().ConfigureAwait(true);
            await Git.ServiceFor(path).StageAsync([path]).ConfigureAwait(true);
        }) : Task.CompletedTask;

    // ------------------------------------------------------------------ branches and remotes

    public Task SwitchBranchAsync() => GitActionAsync(async () =>
    {
        var branches = await Git.BranchesAsync().ConfigureAwait(true);
        var locals = branches.Where(b => !b.IsRemote).Select(b => b.Name).ToHashSet(StringComparer.Ordinal);
        var items = new List<QuickPickItem> { new(Localizer.Get("msg.git.createNewBranchItem", "+ Create New Branch…")) { Tag = "create" } };
        items.AddRange(branches
            .Where(b => !b.IsRemote || !locals.Contains(b.Name[(b.Name.IndexOf('/', StringComparison.Ordinal) + 1)..]))
            .OrderBy(b => b.IsRemote)
            .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .Select(b => new QuickPickItem(b.Name) { Tag = b, Detail = b.IsCurrent ? Localizer.Get("msg.git.current", "current") : b.IsRemote ? Localizer.Get("msg.git.remote", "remote") : b.Upstream }));
        switch (await Palette.ShowAsync(items, Localizer.Get("msg.git.switchToABranch", "Switch to a branch"), Math.Max(0, items.FindIndex(i => i.Tag is GitBranch { IsCurrent: true }))).ConfigureAwait(true))
        {
            case { Tag: "create" }:
                await CreateBranchAsync().ConfigureAwait(true);
                break;
            case { Tag: GitBranch { IsCurrent: false } branch }:
                await SwitchWithChangesAsync(Git, branch).ConfigureAwait(true);
                break;
        }
    });

    public async Task CreateBranchAsync()
    {
        var create = Localizer.Get("msg.git.create", "Create");
        var result = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.git.createBranch", "Create Branch"),
            Localizer.Format("msg.git.newBranchFromAndSwitch", "New branch from {0} (and switch to it):", Git.Status?.Branch ?? "HEAD"),
            [create, Localizer.Get("msg.git.cancel", "Cancel")])
        {
            Input = string.Empty,
            Validate = name => string.IsNullOrWhiteSpace(name) ? Localizer.Get("msg.git.enterAName", "Enter a name.")
                : name.Any(c => char.IsWhiteSpace(c) || c is '~' or '^' or ':' or '?' or '*' or '[' or '\\') || name.Contains("..", StringComparison.Ordinal) ? Localizer.Get("msg.git.notAValidBranchName", "Not a valid branch name.")
                : null,
        }).ConfigureAwait(true);
        if (result.Button == create && result.Input is { } name)
        {
            await GitActionAsync(() => Git.CreateBranchAsync(name.Trim(), switchTo: true)).ConfigureAwait(true);
        }
    }

    public Task MergeBranchAsync() => GitActionAsync(async () =>
    {
        var branches = (await Git.BranchesAsync().ConfigureAwait(true)).Where(b => !b.IsCurrent).ToList();
        var items = branches.Select(b => new QuickPickItem(b.Name) { Tag = b.Name, Detail = b.IsRemote ? Localizer.Get("msg.git.remote", "remote") : null }).ToList();
        if (await Palette.ShowAsync(items, Localizer.Format("msg.git.mergeABranchInto", "Merge a branch into {0}", Git.Status?.Branch ?? "HEAD")).ConfigureAwait(true) is { Tag: string branch })
        {
            try
            {
                await Git.MergeAsync(branch).ConfigureAwait(true);
                StatusBar.ShowMessage(Localizer.Format("msg.git.merged", "Merged {0}.", branch), TimeSpan.FromSeconds(5));
            }
            catch (GitException) when (Git.Status is { IsMerging: true })
            {
                Workbench.Notifications.Warning(Localizer.Format("msg.git.mergingProducedConflictsResolveThemIn", "Merging {0} produced conflicts. Resolve them in the Git Changes window, stage the files and commit, or abort the merge.", branch));
                Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId);
            }
        }
    });

    /// <summary>
    /// Update Branch… (Git → Branches, the Git Changes window's ⋯ menu, the palette): brings a local branch up to date with
    /// its upstream without checking it out and pulling (<see cref="GitService.UpdateBranchAsync"/>, fast-forward only; D38,
    /// question 21). <paramref name="branch"/> is a local branch's name or full ref; with none, a quick pick of the local
    /// branches that have an upstream, the current one first, leaving out (as Pull is hidden there) the current branch
    /// during a merge or rebase and the branch a rebase or bisect here works on. While it runs, the status bar says so
    /// with a cancel button (B23); then it says how many commits came, that the branch was up to date, or that it has
    /// only commits of its own (B24). A notification explains a branch that has diverged, with Checkout (B25), one checked
    /// out in another worktree, with Open in New Window (B26), one with no upstream, and one a merge, rebase or bisect holds.
    /// </summary>
    public Task UpdateBranchAsync(string? branch = null) => GitActionAsync(async () =>
    {
        var branches = await Git.BranchesAsync().ConfigureAwait(true);
        var target = string.IsNullOrWhiteSpace(branch) ? null : branch.Trim();
        if (target is null)
        {
            var held = (await Git.BranchOperationsAsync().ConfigureAwait(true)).Where(o => o.IsThisWorktree).Select(o => o.Branch).ToHashSet(StringComparer.Ordinal);
            var busy = Git.Status?.Operation is "merge" or "rebase";
            var candidates = branches
                .Where(b => b is { IsRemote: false, Upstream: not null } && !held.Contains(b.Name) && !(b.IsCurrent && busy))
                .OrderByDescending(b => b.IsCurrent)
                .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (candidates.Count == 0)
            {
                StatusBar.ShowMessage(Localizer.Get("msg.git.noLocalBranchHasAnUpstream", "No local branch has an upstream branch to update from."), TimeSpan.FromSeconds(5));
                return;
            }

            var items = candidates.Select(b => new QuickPickItem(b.Name)
            {
                Tag = b.Name,
                Detail = b.IsCurrent ? Localizer.Format("msg.git.currentBranchFrom", "current, from {0}", b.Upstream!) : Localizer.Format("msg.git.branchFrom", "from {0}", b.Upstream!),
            }).ToList();
            if (await Palette.ShowAsync(items, Localizer.Get("msg.git.updateWhichBranch", "Update which branch from its upstream?")).ConfigureAwait(true) is not { Tag: string picked })
            {
                return;
            }

            target = picked;
        }

        var name = target.StartsWith("refs/heads/", StringComparison.Ordinal) ? target["refs/heads/".Length..] : target;
        var known = branches.FirstOrDefault(b => !b.IsRemote && b.Name == name);
        using var cancel = new CancellationTokenSource();
        var progress = known?.Upstream is { } upstream
            ? Workbench.Progress.Begin(Localizer.Format("msg.git.updatingBranchFrom", "Updating {0} from {1}", name, upstream), "Git", cancel.Cancel)
            : null;
        GitBranchUpdate update;

        // The drop-down stays open: the row says Updating… where its chips go (B23), then the list reloads (B24).
        GitBranches.SetBusy(name, busy: true);
        try
        {
            update = await Git.UpdateBranchAsync(target, cancel.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.git.updatingBranchWasCancelled", "Updating {0} was cancelled.", name), TimeSpan.FromSeconds(5));
            return;
        }
        finally
        {
            progress?.End();
            GitBranches.SetBusy(name, busy: false);
            if (GitBranches.IsOpen)
            {
                _ = GitBranches.LoadAsync();
            }
        }

        ReportBranchUpdate(update, known);
    });

    /// <summary>What Update Branch did, in the words and with the actions of D38's B24-B26.</summary>
    private void ReportBranchUpdate(GitBranchUpdate update, GitBranch? known)
    {
        var (name, upstream) = (update.Branch, update.Upstream ?? string.Empty);
        switch (update.Outcome)
        {
            case GitBranchUpdateOutcome.Updated:
                StatusBar.ShowMessage(Localizer.Format("msg.git.updatedBranchFromCommits", "Updated {0} from {1}: {2}.", name, upstream, Commits(update.Behind)), TimeSpan.FromSeconds(5));
                break;
            case GitBranchUpdateOutcome.UpToDate:
                StatusBar.ShowMessage(Localizer.Format("msg.git.branchIsAlreadyUpToDateWith", "{0} is already up to date with {1}.", name, upstream), TimeSpan.FromSeconds(5));
                break;
            case GitBranchUpdateOutcome.Ahead:
                StatusBar.ShowMessage(Localizer.Format("msg.git.branchHasNothingToUpdateAhead", "{0} has nothing to update from {1}: it's ahead by {2}, which Push sends.", name, upstream, Commits(update.Ahead)), TimeSpan.FromSeconds(5));
                break;
            case GitBranchUpdateOutcome.Diverged when update.IsCurrent:
                var currentDiverged = Localizer.Format("msg.git.currentBranchHasDiverged", "{0} has diverged from {1}: {2} here, {3} there. Update only fast-forwards; merge {1} into it, or rebase it onto {1}.", name, upstream, Commits(update.Ahead), update.Behind);
                if (GitBranches.IsOpen)
                {
                    GitBranches.ShowBanner(currentDiverged, warning: true);
                    break;
                }

                Workbench.Notifications.Warning(currentDiverged);
                break;
            case GitBranchUpdateOutcome.Diverged:
                var checkout = Localizer.Get("msg.git.checkout", "Checkout");
                var divergedText = Localizer.Format("msg.git.branchHasDiverged", "{0} has diverged from {1}: {2} here, {3} there. Update only fast-forwards; check it out to merge or rebase.", name, upstream, Commits(update.Ahead), update.Behind);
                var branch = known ?? new GitBranch(name, IsRemote: false, IsCurrent: false, update.Upstream, update.Before ?? string.Empty);

                // From the drop-down, its banner with Checkout (B25); from the palette, a notification with the same action.
                if (GitBranches.IsOpen)
                {
                    GitBranches.ShowBanner(divergedText, warning: true, checkout, "branch", () => CheckoutBranchAsync("refs/heads/" + branch.Name));
                    break;
                }

                var diverged = Workbench.Notifications.Warning(divergedText, checkout);
                _ = diverged.Result.ContinueWith(t => { if (t.Result == checkout) { Ui.Post(() => _ = GitActionAsync(() => SwitchWithChangesAsync(Git, branch))); } }, TaskScheduler.Default);
                break;
            case GitBranchUpdateOutcome.CheckedOutElsewhere:
                var where = update.WorktreePath ?? Localizer.Get("msg.git.anotherWorktree", "another worktree");
                var message = update.Operation switch
                {
                    "rebase" => Localizer.Format("msg.git.branchIsBeingRebasedIn", "{0} is being rebased in {1}, so it can't be updated here.", name, where),
                    "bisect" => Localizer.Format("msg.git.branchIsBeingBisectedIn", "{0} is being bisected in {1}, so it can't be updated here.", name, where),
                    _ => Localizer.Format("msg.git.branchIsCheckedOutInCantBeUpdated", "{0} is checked out in {1}, so it can't be updated here. Pull in that window updates it.", name, where),
                };
                if (update.WorktreePath is not { } path)
                {
                    Workbench.Notifications.Warning(message);
                    break;
                }

                var open = Localizer.Get("msg.git.openInNewWindow", "Open in New Window");
                if (GitBranches.IsOpen)
                {
                    // B26: the drop-down's banner says where, with Open in New Window.
                    GitBranches.ShowBanner(message, warning: false, open, "window-new", () =>
                    {
                        StartNewWindow(path);
                        return Task.CompletedTask;
                    });
                    break;
                }

                _ = Workbench.Notifications.Warning(message, open).Result.ContinueWith(t => { if (t.Result == open) { Ui.Post(() => StartNewWindow(path)); } }, TaskScheduler.Default);
                break;
            case GitBranchUpdateOutcome.OperationInProgress:
                Workbench.Notifications.Info(update.Operation switch
                {
                    "merge" => Localizer.Format("msg.git.branchCantBeUpdatedDuringMerge", "{0} can't be updated while a merge is in progress. Commit or abort the merge first.", name),
                    "bisect" => Localizer.Format("msg.git.branchIsBeingBisected", "{0} is being bisected, so it can't be updated now. End the bisect first.", name),
                    _ => Localizer.Format("msg.git.branchIsBeingRebased", "{0} is being rebased, so it can't be updated now. Continue or abort the rebase first.", name),
                });
                break;
            case GitBranchUpdateOutcome.NoUpstream:
                Workbench.Notifications.Info(Localizer.Format("msg.git.branchHasNoUpstream", "{0} has no upstream branch to update from.", name));
                break;
        }
    }

    private static string Commits(int count) => count == 1
        ? Localizer.Get("msg.git.oneCommit", "1 commit")
        : Localizer.Format("msg.git.commitCount", "{0} commits", count);

    /// <summary>Fetch: in the open repository, or with all repositories shown in each (ADR 0085).</summary>
    public Task FetchAsync() => GitChanges.IsAllRepositories
        ? FetchAllAsync()
        : RemoteActionAsync(token => Git.FetchAsync(token), Localizer.Get("msg.git.fetching", "Fetching…"));

    public Task PullAsync() => GitChanges.IsAllRepositories
        ? PullAllAsync()
        : RemoteActionAsync(token => Git.PullAsync(token), Localizer.Get("msg.git.pulling", "Pulling…"));

    public Task PushAsync() => GitChanges.IsAllRepositories
        ? PushAllAsync()
        : RemoteActionAsync(token => Git.PushAsync(token), Localizer.Get("msg.git.pushing", "Pushing…"));

    /// <summary>Pulls, then pushes the branch's own commits.</summary>
    public Task SyncAsync() => GitChanges.IsAllRepositories ? SyncAllAsync() : RemoteActionAsync(async token =>
    {
        if (Git.Status?.Upstream is not null)
        {
            await Git.PullAsync(token).ConfigureAwait(true);
        }

        await Git.PushAsync(token).ConfigureAwait(true);
    }, Localizer.Get("msg.git.syncing", "Syncing…"));

    /// <summary>
    /// A fetch, pull, push or sync: <see cref="GitActionAsync"/>, with Git Changes showing <paramref name="progress"/> under the
    /// branch over a running bar and a Cancel that kills git, as the classic IDE does, and a cancellable task in the status bar.
    /// </summary>
    private async Task RemoteActionAsync(Func<CancellationToken, Task> action, string progress)
    {
        using var shown = GitChanges.BeginProgress(progress);
        var task = Workbench.Progress.Begin(progress.TrimEnd('…'), "Git", shown.Cancel);
        var cancelled = false;
        try
        {
            await GitActionAsync(async () =>
            {
                try
                {
                    await action(shown.Token).ConfigureAwait(true);
                }
                catch (OperationCanceledException) when (shown.IsCancellationRequested)
                {
                    cancelled = true;
                }
            }).ConfigureAwait(true);
        }
        finally
        {
            task.End();
        }

        if (cancelled)
        {
            var message = Localizer.Get("msg.git.cancelled", "Cancelled.");
            GitLog.AppendLine(progress + " " + message);
            StatusBar.ShowMessage(message, TimeSpan.FromSeconds(4));
        }
    }

    public Task AbortMergeAsync() => GitActionAsync(() => Git.AbortMergeAsync());

    public Task CommitFromCommandAsync()
    {
        Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId, focus: true);
        return Task.CompletedTask;
    }
}
