using System.Globalization;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Git;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Settings;

namespace Codalus.Shell;

/// <summary>
/// Git depth (M13): history, file and line history, revision comparisons, the merge editor, operations in progress,
/// stash, cherry-pick, revert, reset, rebase (also interactive), tags, remotes, clone and init, ignoring, submodules.
/// </summary>
public sealed partial class ShellHost
{
    private string? _templateLoadedFor;

    /// <summary>Context keys and the commit template, after each status refresh.</summary>
    private void UpdateGitDepthStatus()
    {
        var operation = OperationRepository();
        Workbench.Context.Set("gitOperation", operation.Status?.Operation);
        Workbench.Context.Set("gitHasConflicts", operation.Status?.Conflicts.Any() == true);
        GitChanges.OperationRepository = operation;
        GitChanges.Operation = operation.Status?.Operation;
        if (Repo.Root is { } root && _templateLoadedFor != root)
        {
            _templateLoadedFor = root;
            _ = LoadCommitTemplateAsync();
        }
    }

    /// <summary>Prefills an empty commit message with the repository's <c>commit.template</c>.</summary>
    private async Task LoadCommitTemplateAsync()
    {
        try
        {
            if (await Repo.CommitTemplateAsync().ConfigureAwait(true) is { Length: > 0 } template && string.IsNullOrEmpty(GitChanges.Message))
            {
                GitChanges.Message = template.TrimEnd();
            }
        }
        catch (Exception ex) when (ex is GitException or IOException or InvalidOperationException)
        {
        }
    }

    // ------------------------------------------------------------------ history

    /// <summary>
    /// Opens the history window for a query (all branches by default), of <paramref name="repository"/>: by default the
    /// repository of the file or lines it's for, else the one a command runs in (<see cref="Repo"/>). With every repository
    /// shown and none given, it asks which one (ADR 0085), the solution's own first.
    /// </summary>
    public async Task<GitHistoryDocument?> ShowHistoryAsync(GitLogQuery? query = null, string? title = null, (string Path, int Start, int End)? lines = null, GitService? repository = null)
    {
        if (Git.Root is null)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.theOpenSolutionIsNotIn", "The open solution is not in a git repository."), TimeSpan.FromSeconds(4));
            return null;
        }

        var path = lines?.Path ?? query?.Path;
        repository ??= path is not null ? Git.ServiceFor(path) : _repository.Value;
        if (repository is null && GitChanges.IsAllRepositories)
        {
            var items = GitChanges.Services.Select(s => new QuickPickItem(s.Name) { Detail = s.Root, Tag = s }).ToList();
            if (await Palette.ShowAsync(items, Localizer.Get("msg.allRepositories.historyOfWhichRepository", "The history of which repository?")).ConfigureAwait(true) is not { Tag: GitService picked })
            {
                return null;
            }

            repository = picked;
        }

        var git = repository ?? Git;
        query ??= new GitLogQuery { AllBranches = true };
        var id = "git-history:" + (lines is { } l ? $"{l.Path}:{l.Start.ToString(CultureInfo.InvariantCulture)}-{l.End.ToString(CultureInfo.InvariantCulture)}" : $"{query.Path}|{query.Revision}|{query.AllBranches}")
            + (git == Git ? string.Empty : "@" + git.Root);
        if (Layout.FindDocument<GitHistoryDocument>(id) is { } open)
        {
            Layout.OpenDocument(open, focus: true);
            return open;
        }

        // With several repositories, the title says whose history it is; its commands run there.
        title ??= Localizer.Get("msg.gitDepth.history", "History");
        if (git != Git || GitChanges.IsAllRepositories)
        {
            title = $"{title} ({git.Name})";
        }

        var viewModel = NewHistory(git, query, title, canShowAllBranches: false, lines);
        var document = new GitHistoryDocument(viewModel, id);
        Layout.OpenDocument(document, focus: true);
        await GitActionAsync(viewModel.LoadAsync).ConfigureAwait(true);
        return document;
    }

    /// <summary>
    /// The file a Git command acts on: the Solution Explorer's selected item while it has the focus (its context menu acts
    /// on the item right-clicked, as Run Custom Tool's does), else the active editor's file, else that selection.
    /// </summary>
    private string? ExplorerSelectionOrActiveFile() =>
        Equals(Workbench.Context.GetValue("focusedView"), ViewModels.SolutionExplorerViewModel.ToolWindowId) && Explorer.Selected?.Node.Path is { } selected
            ? selected
            : Layout.ActiveDocument is CodeEditorDocument { Model.Path: { } file } ? file : Explorer.Selected?.Node.Path;

    /// <summary>
    /// The history of the Solution Explorer's selected file or folder while it has the focus (its context menu), else of
    /// the active document's file.
    /// </summary>
    public Task ShowFileHistoryAsync()
    {
        var path = ExplorerSelectionOrActiveFile();
        return path is null
            ? Task.CompletedTask
            : ShowHistoryAsync(new GitLogQuery { Path = path }, "History: " + Path.GetFileName(path));
    }

    /// <summary>
    /// Peek Change (ADR 0008): the working-tree diff under the caret's change in the active editor, as a change marker's
    /// click opens it; closes it when it is open there. The status bar says so when the line has no change.
    /// </summary>
    public Task PeekChangeAsync()
    {
        if (ActiveEditor?.View is { } view && !view.ToggleChangePeek())
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.noChangeOnThisLine", "This line has no changes to peek at."), TimeSpan.FromSeconds(4));
        }

        return Task.CompletedTask;
    }

    /// <summary>The commits that changed the selected lines (or the caret's line).</summary>
    public Task ShowLineHistoryAsync()
    {
        if (ActiveEditor is not { Controller: { } controller, Model: { } model })
        {
            return Task.CompletedTask;
        }

        var editor = controller.Editor;
        var first = editor.Document.GetLineByOffset(editor.SelectionStart).LineNumber;
        var last = editor.Document.GetLineByOffset(Math.Max(editor.SelectionStart, editor.SelectionStart + Math.Max(0, editor.SelectionLength - 1))).LineNumber;
        return ShowHistoryAsync(null, $"History: {model.Name} ({first.ToString(CultureInfo.InvariantCulture)}–{last.ToString(CultureInfo.InvariantCulture)})", (model.Path, first, last));
    }

    /// <summary>The commit that last changed the caret's line (blame), in the history.</summary>
    public Task ShowCommitAtCaretAsync() => GitActionAsync(async () =>
    {
        if (ActiveEditor is not { Controller: { } controller, Model: { } model })
        {
            return;
        }

        var line = controller.Editor.TextArea.Caret.Line;
        var blame = await Repo.BlameAsync(model.Path, model.Text.Text).ConfigureAwait(true);
        if (blame.FirstOrDefault(r => line >= r.StartLine && line < r.StartLine + r.LineCount) is not { IsUncommitted: false } range)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.thisLineIsntCommittedYet", "This line isn't committed yet."), TimeSpan.FromSeconds(4));
            return;
        }

        await ShowCommitAsync(range.Commit, Git.ServiceFor(model.Path)).ConfigureAwait(true);
    });

    /// <summary>Compares the active file with its version on a branch, tag or commit.</summary>
    public Task CompareWithRevisionAsync() => GitActionAsync(async () =>
    {
        if (ActiveEditor is not { Model: { } model })
        {
            return;
        }

        var items = new List<QuickPickItem> { new("HEAD") { Tag = "HEAD", Detail = Localizer.Get("msg.gitDepth.theLastCommit", "the last commit") } };
        items.AddRange((await Repo.BranchesAsync().ConfigureAwait(true)).Where(b => !b.IsCurrent).Select(b => new QuickPickItem(b.Name) { Tag = b.Name, Detail = b.IsRemote ? Localizer.Get("msg.gitDepth.remoteBranch", "remote branch") : Localizer.Get("msg.gitDepth.branch", "branch") }));
        items.AddRange((await Repo.TagsAsync().ConfigureAwait(true)).Select(t => new QuickPickItem(t.Name) { Tag = t.Name, Detail = Localizer.Get("msg.gitDepth.tag", "tag") }));
        items.Add(new QuickPickItem(Localizer.Get("msg.gitDepth.anotherCommit", "Another Commit…")) { Tag = "commit" });
        var picked = await Palette.ShowAsync(items, Localizer.Format("msg.gitDepth.compareWith", "Compare {0} with", model.Name)).ConfigureAwait(true);
        var revision = picked?.Tag as string;
        if (revision == "commit")
        {
            var compare = Localizer.Get("msg.gitDepth.compare", "Compare");
            var answer = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.compareWithCommit", "Compare with Commit"), Localizer.Get("msg.gitDepth.aCommitHashOrRevision", "A commit hash or revision (main~3, v1.0^…):"), [compare, Localizer.Get("msg.gitDepth.cancel", "Cancel")]) { Input = string.Empty }).ConfigureAwait(true);
            revision = answer.Button == compare && answer.Input is { Length: > 0 } input ? input.Trim() : null;
        }

        if (revision is null)
        {
            return;
        }

        if (await Repo.ResolveAsync(revision).ConfigureAwait(true) is null)
        {
            throw new GitException($"'{revision}' isn't a commit.", -1);
        }

        var path = model.Path;
        var git = Git.ServiceFor(path);
        await OpenRevisionDiffAsync(path, $"{revision}↔{path}", revision, async () => await git.ShowAsync(path, revision).ConfigureAwait(true) ?? string.Empty, Localizer.Get("msg.gitDepth.workingTree", "Working tree"), () => Task.FromResult(model.Text.Text)).ConfigureAwait(true);
    });

    private async Task OpenRevisionDiffAsync(string path, string key, string oldTitle, Func<Task<string>> oldText, string newTitle, Func<Task<string>> newText)
    {
        var viewModel = new DiffViewModel(path, key, oldTitle, oldText, newTitle, newText);
        var document = Layout.FindDocument<DiffDocument>("diff:revisions:" + key) ?? NewDiffDocument(viewModel);
        await document.ViewModel.LoadAsync().ConfigureAwait(true);
        Layout.OpenDocument(document, focus: true);
    }

    /// <summary>A command on a commit of the history.</summary>
    private Task CommitActionAsync(string action, GitCommit commit) => GitActionAsync(async () =>
    {
        switch (action)
        {
            case "details":
                await ShowCommitAsync(commit.Hash, Repo).ConfigureAwait(true);
                return;
            case "checkout":
                await Repo.CheckoutAsync(commit.Hash).ConfigureAwait(true);
                break;
            case "branch":
                if (await AskNameAsync(Localizer.Get("msg.gitDepth.newBranch", "New Branch"), Localizer.Format("msg.gitDepth.aNewBranchAtAndSwitch", "A new branch at {0} (and switch to it):", commit.ShortHash), Localizer.Get("msg.gitDepth.create", "Create")) is { } branch)
                {
                    await Repo.CreateBranchAtAsync(branch, commit.Hash, switchTo: true).ConfigureAwait(true);
                }

                break;
            case "tag":
                await CreateTagAsync(commit.Hash).ConfigureAwait(true);
                break;
            case "cherryPick":
                await StopOnConflictAsync(() => Repo.CherryPickAsync(commit.Hash), Localizer.Get("msg.gitDepth.cherryPicking", "Cherry-picking")).ConfigureAwait(true);
                break;
            case "revert":
                await StopOnConflictAsync(() => Repo.RevertAsync(commit.Hash), Localizer.Get("msg.gitDepth.reverting", "Reverting")).ConfigureAwait(true);
                break;
            case "reset-soft" or "reset-mixed":
                await Repo.ResetAsync(commit.Hash, action[6..]).ConfigureAwait(true);
                break;
            case "reset-hard":
                var reset = Localizer.Get("msg.gitDepth.reset", "Reset");
                var cancelReset = Localizer.Get("msg.gitDepth.cancel", "Cancel");
                var answer = await Dialogs.ShowAsync(new DialogRequest(
                    Localizer.Format("msg.gitDepth.resetTo", "Reset {0} to {1}?", Repo.Status?.Branch ?? "HEAD", commit.ShortHash),
                    Localizer.Get("msg.gitDepth.everyUncommittedChangeWillBeLost", "Every uncommitted change will be lost, and the commits after it leave the branch."),
                    [reset, cancelReset]) { DefaultButton = cancelReset }).ConfigureAwait(true);
                if (answer.Button == reset)
                {
                    await Repo.ResetAsync(commit.Hash, "hard").ConfigureAwait(true);
                }

                break;
            case "rebaseInteractive":
                await InteractiveRebaseAsync(commit.Hash, commit.ShortHash).ConfigureAwait(true);
                break;
            case "copyHash":
                if (Window?.Clipboard is { } clipboard)
                {
                    await Codalus.Shell.Infrastructure.SafeClipboard.TrySetTextAsync(clipboard, commit.Hash).ConfigureAwait(true);
                }

                break;
        }

        await RefreshHistoryAsync().ConfigureAwait(true);
    });

    private async Task RefreshHistoryAsync()
    {
        foreach (var history in Layout.Documents.OfType<GitHistoryDocument>())
        {
            await history.ViewModel.ReloadAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Runs an operation that may stop on conflicts; then says so and shows Git Changes.</summary>
    private async Task StopOnConflictAsync(Func<Task> operation, string what)
    {
        try
        {
            await operation().ConfigureAwait(true);
        }
        catch (GitException) when (Repo.Status is { Operation: not null })
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.gitDepth.stoppedOnConflictsResolveThemThe", "{0} stopped on conflicts. Resolve them (the merge editor opens from Git Changes), then Continue, or Abort.", what));
            Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId);
        }
    }

    private async Task<string?> AskNameAsync(string title, string message, string button, string initial = "")
    {
        var answer = await Dialogs.ShowAsync(new DialogRequest(title, message, [button, Localizer.Get("msg.gitDepth.cancel", "Cancel")])
        {
            Input = initial,
            Validate = name => string.IsNullOrWhiteSpace(name) ? Localizer.Get("msg.gitDepth.enterAName", "Enter a name.")
                : name.Any(c => char.IsWhiteSpace(c) || c is '~' or '^' or ':' or '?' or '*' or '[' or '\\') || name.Contains("..", StringComparison.Ordinal) ? Localizer.Get("msg.gitDepth.notAValidName", "Not a valid name.")
                : null,
        }).ConfigureAwait(true);
        return answer.Button == button ? answer.Input?.Trim() : null;
    }

    // ------------------------------------------------------------------ the operation in progress and conflicts

    public Task ContinueOperationAsync() => InRepositoryAsync(_repository.Value ?? OperationRepository(), () => GitActionAsync(async () =>
    {
        if (Repo.Status?.Conflicts.Any() == true)
        {
            throw new GitException("Resolve the conflicts first (open each in the merge editor, or stage it).", -1);
        }

        await StopOnConflictAsync(() => Repo.ContinueAsync(), Localizer.Get("msg.gitDepth.continuing", "Continuing")).ConfigureAwait(true);
        await RefreshHistoryAsync().ConfigureAwait(true);
    }));

    public Task AbortOperationAsync() => InRepositoryAsync(_repository.Value ?? OperationRepository(), () => GitActionAsync(async () =>
    {
        await Repo.AbortAsync().ConfigureAwait(true);
        await RefreshHistoryAsync().ConfigureAwait(true);
    }));

    public Task SkipOperationAsync() => InRepositoryAsync(_repository.Value ?? OperationRepository(), () => GitActionAsync(() => StopOnConflictAsync(() => Repo.SkipAsync(), Localizer.Get("msg.gitDepth.continuing", "Continuing"))));

    /// <summary>Opens a conflicted file in the merge editor.</summary>
    public Task<MergeEditorDocument?> OpenMergeEditorAsync(string path) => GitActionResultAsync(async () =>
    {
        if (Layout.FindDocument<MergeEditorDocument>(MergeEditorDocument.IdFor(path)) is { } open)
        {
            Layout.OpenDocument(open, focus: true);
            return open;
        }

        var git = Git.ServiceFor(path);
        var (@base, ours, theirs) = await git.ConflictVersionsAsync(path).ConfigureAwait(true);
        var (result, format) = File.Exists(path) ? TextFiles.Decode(await File.ReadAllBytesAsync(path).ConfigureAwait(true)) : (string.Empty, TextFileFormat.Default);
        var remerged = @base is not null && ours is not null && theirs is not null && await git.IsGitsOwnMergeAsync(path, result).ConfigureAwait(true)
            ? await Task.Run(() => ThreeWayMerge.Remerge(@base, ours, theirs, result)).ConfigureAwait(true)
            : null;
        MergeEditorDocument? document = null;
        var viewModel = new MergeEditorViewModel(path, result, ours, theirs, @base, async text =>
        {
            await git.ResolveAsync(path, text, format.Encoding).ConfigureAwait(true);
            if (_models.TryGetValue(Path.GetFullPath(path), out var model) && !model.IsModified)
            {
                await model.ReloadAsync(CancellationToken.None).ConfigureAwait(true);
            }

            if (document is not null)
            {
                Layout.CloseDocument(document);
            }

            StatusBar.ShowMessage(Localizer.Format("msg.gitDepth.isResolved", "{0} is resolved.", Path.GetFileName(path)), TimeSpan.FromSeconds(5));
        }, CurrentBranchFor(path), format: format, remerged: remerged);
        document = new MergeEditorDocument(SetUpMergeEditor(viewModel), EditorFont);
        Layout.OpenDocument(document, focus: true);
        return document;
    });

    /// <summary>The branch a merge goes into, for the merge editor's "Current: develop" (null outside a merge).</summary>
    private string? CurrentBranchFor(string path) =>
        Git.ServiceFor(path).Status is { Operation: "merge", Branch: { } branch } status
        && Path.GetFullPath(path).StartsWith(Path.GetFullPath(status.Root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? branch
            : null;

    /// <summary>The merge editor's layout from the settings (saved back when its gear menu changes it), and its shortcuts.</summary>
    private MergeEditorViewModel SetUpMergeEditor(MergeEditorViewModel viewModel)
    {
        viewModel.LoadLayout(
            Workbench.Settings.GetString(BuiltIns.MergeEditorLayoutSetting, MergeEditorViewModel.LayoutSourcesAbove),
            Workbench.Settings.GetBoolean(BuiltIns.MergeEditorIncomingOnLeftSetting, true));
        viewModel.SaveLayout = vm => _ = SaveMergeEditorLayoutAsync(vm);
        viewModel.ShortcutFor = command => Workbench.Keybindings.GetBinding(command)?.ToLabel(Workbench.Platform);
        viewModel.Services = DiffServices;
        return viewModel;
    }

    private async Task SaveMergeEditorLayoutAsync(MergeEditorViewModel viewModel)
    {
        try
        {
            await Workbench.Settings.SetAsync(BuiltIns.MergeEditorLayoutSetting, viewModel.Layout, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
            await Workbench.Settings.SetAsync(BuiltIns.MergeEditorIncomingOnLeftSetting, viewModel.IncomingOnLeft, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Workbench.Log.AppendLine($"[merge] The merge editor's layout wasn't saved: {ex.Message}");
        }
    }

    /// <summary>Runs a merge editor command on the active merge editor.</summary>
    public Task OnMergeEditorAsync(Action<MergeEditorViewModel> action)
    {
        if (Layout.ActiveDocument is MergeEditorDocument document)
        {
            action(document.ViewModel);
        }

        return Task.CompletedTask;
    }

    /// <summary><c>git.mergeEditor.acceptMerge</c>: Accept Merge in the active merge editor.</summary>
    public async Task AcceptActiveMergeAsync()
    {
        if (Layout.ActiveDocument is not MergeEditorDocument document)
        {
            return;
        }

        try
        {
            await document.ViewModel.AcceptAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GitException or InvalidOperationException or IOException)
        {
            ReportGitError(ex);
        }
    }

    /// <summary>
    /// <c>codalus merge LOCAL REMOTE BASE MERGED</c> (git mergetool): the merge editor on git's four files. True when the
    /// result was accepted (written to MERGED); false when the tab was closed without it.
    /// </summary>
    public async Task<bool> MergeFilesAsync(string local, string remote, string @base, string merged)
    {
        static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        if (Layout.FindDocument<MergeEditorDocument>(MergeEditorDocument.IdFor(merged)) is { } old)
        {
            Layout.CloseDocument(old);
        }

        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        MergeEditorDocument? document = null;
        var (result, format) = File.Exists(merged) ? TextFiles.Decode(await File.ReadAllBytesAsync(merged).ConfigureAwait(true)) : (string.Empty, TextFileFormat.Default);
        var remerged = await Git.ServiceFor(merged).IsGitsOwnMergeOfFilesAsync(local, @base, remote, result).ConfigureAwait(true)
            ? await Task.Run(() => ThreeWayMerge.Remerge(Read(@base), Read(local), Read(remote), result)).ConfigureAwait(true)
            : null;
        var viewModel = new MergeEditorViewModel(merged, result, Read(local), Read(remote), Read(@base), async text =>
        {
            await File.WriteAllTextAsync(merged, text, format.Encoding).ConfigureAwait(true);
            done.TrySetResult(true);
            if (document is not null)
            {
                Layout.CloseDocument(document);
            }
        }, CurrentBranchFor(merged), format: format, remerged: remerged);
        document = new MergeEditorDocument(SetUpMergeEditor(viewModel), EditorFont);
        void OnClosed(object? sender, Docking.ShellDocument closed)
        {
            if (closed == document)
            {
                Layout.DocumentClosed -= OnClosed;
                done.TrySetResult(false);
            }
        }

        Layout.DocumentClosed += OnClosed;
        Layout.OpenDocument(document, focus: true);
        return await done.Task.ConfigureAwait(true);
    }

    /// <summary><c>codalus --wait FILE</c> (git's core.editor): opens the file and returns when its tab closes.</summary>
    public async Task<bool> EditAndWaitAsync(string file)
    {
        if (await OpenFileAsync(file).ConfigureAwait(true) is not { } document)
        {
            return false;
        }

        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnClosed(object? sender, Docking.ShellDocument closed)
        {
            if (closed is CodeEditorDocument editor && Codalus.Workbench.Projects.SolutionService.PathComparer.Equals(editor.Model.Path, document.Model.Path)
                && !Layout.Documents.OfType<CodeEditorDocument>().Any(d => d != closed && Codalus.Workbench.Projects.SolutionService.PathComparer.Equals(d.Model.Path, document.Model.Path)))
            {
                Layout.DocumentClosed -= OnClosed;
                done.TrySetResult(true);
            }
        }

        Layout.DocumentClosed += OnClosed;
        StatusBar.ShowMessage(Localizer.Format("msg.gitDepth.waitingCloseWhenYoureDoneEditing", "Waiting: close {0} when you're done editing.", Path.GetFileName(file)), TimeSpan.FromSeconds(10));
        return await done.Task.ConfigureAwait(true);
    }

    private async Task<T?> GitActionResultAsync<T>(Func<Task<T>> action)
        where T : class
    {
        T? result = null;
        await GitActionAsync(async () => result = await action().ConfigureAwait(true)).ConfigureAwait(true);
        return result;
    }

    /// <summary>Resolves a conflicted file by taking a whole side.</summary>
    public Task ResolveWithSideAsync(string path, bool ours) => GitActionAsync(() => Git.ServiceFor(path).ResolveWithAsync(path, ours));

    // ------------------------------------------------------------------ stash

    public Task StashAsync() => GitChanges.IsAllRepositories && _repository.Value is null ? StashAllRepositoriesAsync() : GitActionAsync(async () =>
    {
        var stashButton = Localizer.Get("msg.gitDepth.stash", "Stash");
        var answer = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.stashChanges", "Stash Changes"), Localizer.Get("msg.gitDepth.aMessageForTheStashOptional", "A message for the stash (optional):"), [stashButton, Localizer.Get("msg.gitDepth.cancel", "Cancel")])
        {
            Input = string.Empty,
            Choices = [new DialogChoice("untracked", Localizer.Get("msg.gitDepth.includeUntrackedFiles", "Include untracked files"), false)],
        }).ConfigureAwait(true);
        if (answer.Button == stashButton)
        {
            await Repo.StashAsync(answer.Input?.Trim(), answer.Checked.Contains("untracked")).ConfigureAwait(true);
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.changesStashed", "Changes stashed."), TimeSpan.FromSeconds(4));
        }
    });

    /// <summary>The stashes: apply, pop or drop one.</summary>
    public Task ShowStashesAsync() => GitActionAsync(async () =>
    {
        var stashes = await Repo.StashesAsync().ConfigureAwait(true);
        if (stashes.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.noStashes", "No stashes."), TimeSpan.FromSeconds(4));
            return;
        }

        if (await Palette.ShowAsync([.. stashes.Select(s => new QuickPickItem(s.Message) { Detail = s.Name, Tag = s })], Localizer.Get("msg.gitDepth.stashes", "Stashes")).ConfigureAwait(true) is not { Tag: GitStash stash })
        {
            return;
        }

        switch ((await Palette.ShowAsync([new(Localizer.Get("msg.gitDepth.apply", "Apply")) { Tag = "apply" }, new(Localizer.Get("msg.gitDepth.popApplyAndDrop", "Pop (apply and drop)")) { Tag = "pop" }, new(Localizer.Get("msg.gitDepth.drop", "Drop")) { Tag = "drop" }], stash.Message).ConfigureAwait(true))?.Tag)
        {
            case "apply":
                await Repo.ApplyStashAsync(stash, pop: false).ConfigureAwait(true);
                break;
            case "pop":
                await Repo.ApplyStashAsync(stash, pop: true).ConfigureAwait(true);
                break;
            case "drop":
                await Repo.DropStashAsync(stash).ConfigureAwait(true);
                break;
        }
    });

    /// <summary>Drops a stash (by its <c>stash@{n}</c> name) after asking.</summary>
    public Task DropStashAsync(string name) => GitActionAsync(async () =>
    {
        if ((await Repo.StashesAsync().ConfigureAwait(true)).FirstOrDefault(s => s.Name == name) is not { } stash)
        {
            return;
        }

        var drop = Localizer.Get("msg.gitDepth.drop", "Drop");
        var cancel = Localizer.Get("msg.gitDepth.cancel", "Cancel");
        var choice = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Format("msg.gitDepth.dropStash", "Drop {0}?", stash.Name),
            Localizer.Format("msg.gitDepth.theStashWillBeDeleted", "“{0}” will be deleted.", stash.Message),
            [drop, cancel]) { DefaultButton = cancel }).ConfigureAwait(true);
        if (choice.Button == drop)
        {
            await Repo.DropStashAsync(stash).ConfigureAwait(true);
        }
    });

    /// <summary>Drops every stash after asking.</summary>
    public Task DropAllStashesAsync() => GitChanges.IsAllRepositories && _repository.Value is null ? DropAllRepositoriesStashesAsync() : GitActionAsync(async () =>
    {
        var count = (await Repo.StashesAsync().ConfigureAwait(true)).Count;
        if (count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.noStashes", "No stashes."), TimeSpan.FromSeconds(4));
            return;
        }

        var dropAll = Localizer.Get("msg.gitDepth.dropAll", "Drop All");
        var cancel = Localizer.Get("msg.gitDepth.cancel", "Cancel");
        var choice = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.gitDepth.dropAllStashes", "Drop all stashes?"),
            Localizer.Format("msg.gitDepth.allStashesWillBeDeleted", "{0} stash(es) will be deleted. This can't be undone.", count.ToString(CultureInfo.CurrentCulture)),
            [dropAll, cancel]) { DefaultButton = cancel }).ConfigureAwait(true);
        if (choice.Button == dropAll)
        {
            await Repo.ClearStashesAsync().ConfigureAwait(true);
        }
    });

    // ------------------------------------------------------------------ rebase

    public Task RebaseAsync() => GitActionAsync(async () =>
    {
        var branches = (await Repo.BranchesAsync().ConfigureAwait(true)).Where(b => !b.IsCurrent).ToList();
        if (await Palette.ShowAsync([.. branches.Select(b => new QuickPickItem(b.Name) { Tag = b.Name, Detail = b.IsRemote ? Localizer.Get("msg.gitDepth.remote", "remote") : null })], Localizer.Format("msg.gitDepth.rebaseOnto", "Rebase {0} onto", Repo.Status?.Branch ?? "HEAD")).ConfigureAwait(true) is { Tag: string onto })
        {
            await StopOnConflictAsync(() => Repo.RebaseAsync(onto), Localizer.Get("msg.gitDepth.theRebase", "The rebase")).ConfigureAwait(true);
            await RefreshHistoryAsync().ConfigureAwait(true);
        }
    });

    /// <summary>The interactive rebase editor for the commits after <paramref name="onto"/> (asks for it when null).</summary>
    public Task InteractiveRebaseAsync() => GitActionAsync(async () =>
    {
        var branches = (await Repo.BranchesAsync().ConfigureAwait(true)).Where(b => !b.IsCurrent).ToList();
        var items = new List<QuickPickItem> { new("HEAD~5") { Tag = "HEAD~5", Detail = Localizer.Get("msg.gitDepth.theLastFiveCommits", "the last five commits") } };
        items.AddRange(branches.Select(b => new QuickPickItem(b.Name) { Tag = b.Name, Detail = b.IsRemote ? Localizer.Get("msg.gitDepth.remote", "remote") : null }));
        if (await Palette.ShowAsync(items, Localizer.Get("msg.gitDepth.rebaseInteractivelyOnto", "Rebase interactively onto (or pick a commit in the history)")).ConfigureAwait(true) is { Tag: string onto })
        {
            await InteractiveRebaseAsync(onto, onto).ConfigureAwait(true);
        }
    });

    private async Task InteractiveRebaseAsync(string onto, string title)
    {
        var steps = await Repo.RebaseTodoAsync(onto).ConfigureAwait(true);
        if (steps.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.gitDepth.noCommitsAfterToRebase", "No commits after {0} to rebase.", title), TimeSpan.FromSeconds(5));
            return;
        }

        if (Layout.FindDocument<InteractiveRebaseDocument>(InteractiveRebaseDocument.DocumentId) is { } old)
        {
            Layout.CloseDocument(old);
        }

        InteractiveRebaseDocument? document = null;
        var viewModel = new InteractiveRebaseViewModel(onto, title, steps, async chosen =>
        {
            try
            {
                await Repo.RebaseInteractiveAsync(onto, chosen).ConfigureAwait(true);
                StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.rebased", "Rebased."), TimeSpan.FromSeconds(5));
            }
            finally
            {
                await RefreshHistoryAsync().ConfigureAwait(true);
                if (Repo.Status is { Operation: "rebase" })
                {
                    Workbench.Notifications.Warning(Localizer.Get("msg.gitDepth.theRebaseStoppedOnConflictsResolve", "The rebase stopped on conflicts. Resolve them, then Continue, or Abort."));
                    Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId);
                }
            }
        });
        viewModel.Finished += (_, _) =>
        {
            if (document is not null && !viewModel.HasError)
            {
                Layout.CloseDocument(document);
            }
        };
        document = new InteractiveRebaseDocument(viewModel);
        Layout.OpenDocument(document, focus: true);
    }

    // ------------------------------------------------------------------ tags and remotes

    private async Task CreateTagAsync(string? hash)
    {
        var create = Localizer.Get("msg.gitDepth.create", "Create");
        var answer = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.createTag", "Create Tag"), Localizer.Format("msg.gitDepth.aTagAtAMessageMakesIt", "A tag at {0} (a message makes it annotated):", hash is null ? "HEAD" : hash[..Math.Min(8, hash.Length)]), [create, Localizer.Get("msg.gitDepth.cancel", "Cancel")])
        {
            Input = string.Empty,
            Validate = name => string.IsNullOrWhiteSpace(name) || name.Any(char.IsWhiteSpace) ? Localizer.Get("msg.gitDepth.enterANameWithoutSpaces", "Enter a name without spaces.") : null,
        }).ConfigureAwait(true);
        if (answer.Button != create || answer.Input is not { } name)
        {
            return;
        }

        var message = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.tagMessage", "Tag Message"), Localizer.Format("msg.gitDepth.aMessageForEmptyALightweight", "A message for {0} (empty: a lightweight tag):", name.Trim()), [Localizer.Get("msg.gitDepth.ok", "OK")]) { Input = string.Empty }).ConfigureAwait(true);
        await Repo.CreateTagAsync(name.Trim(), hash, message.Input?.Trim()).ConfigureAwait(true);
    }

    /// <summary>Tags: create, push, delete.</summary>
    public Task ManageTagsAsync() => GitActionAsync(async () =>
    {
        var items = new List<QuickPickItem> { new(Localizer.Get("msg.gitDepth.createTagItem", "+ Create Tag…")) { Tag = "create" } };
        items.AddRange((await Repo.TagsAsync().ConfigureAwait(true)).Select(t => new QuickPickItem(t.Name) { Tag = t, Detail = t.Message ?? t.Commit[..Math.Min(8, t.Commit.Length)] }));
        switch (await Palette.ShowAsync(items, Localizer.Get("msg.gitDepth.tags", "Tags")).ConfigureAwait(true))
        {
            case { Tag: "create" }:
                await CreateTagAsync(null).ConfigureAwait(true);
                break;
            case { Tag: GitTag tag }:
                switch ((await Palette.ShowAsync([new(Localizer.Get("msg.gitDepth.pushToOrigin", "Push to origin")) { Tag = "push" }, new(Localizer.Get("msg.gitDepth.delete", "Delete")) { Tag = "delete" }, new(Localizer.Get("msg.gitDepth.deleteFromOrigin", "Delete from origin")) { Tag = "deleteRemote" }], tag.Name).ConfigureAwait(true))?.Tag)
                {
                    case "push":
                        await Repo.PushTagAsync(tag.Name).ConfigureAwait(true);
                        break;
                    case "delete":
                        await Repo.DeleteTagAsync(tag.Name).ConfigureAwait(true);
                        break;
                    case "deleteRemote":
                        await Repo.DeleteRemoteTagAsync(tag.Name).ConfigureAwait(true);
                        break;
                }

                break;
        }
    });

    /// <summary>Remotes: add, rename, change the URL, remove.</summary>
    public Task ManageRemotesAsync() => GitActionAsync(async () =>
    {
        var items = new List<QuickPickItem> { new(Localizer.Get("msg.gitDepth.addRemoteItem", "+ Add Remote…")) { Tag = "add" } };
        items.AddRange((await Repo.RemotesAsync().ConfigureAwait(true)).Select(r => new QuickPickItem(r.Name) { Tag = r, Detail = r.FetchUrl }));
        switch (await Palette.ShowAsync(items, Localizer.Get("msg.gitDepth.remotes", "Remotes")).ConfigureAwait(true))
        {
            case { Tag: "add" }:
                var add = Localizer.Get("msg.gitDepth.add", "Add");
                if (await AskNameAsync(Localizer.Get("msg.gitDepth.addRemote", "Add Remote"), Localizer.Get("msg.gitDepth.theRemotesName", "The remote's name:"), Localizer.Get("msg.gitDepth.next", "Next"), "origin") is { } name
                    && await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.addRemote", "Add Remote"), Localizer.Format("msg.gitDepth.theUrlOf", "The URL of {0}:", name), [add, Localizer.Get("msg.gitDepth.cancel", "Cancel")]) { Input = string.Empty }).ConfigureAwait(true) is { Button: var addButton, Input: { Length: > 0 } url }
                    && addButton == add)
                {
                    await Repo.AddRemoteAsync(name, url.Trim()).ConfigureAwait(true);
                }

                break;
            case { Tag: GitRemote remote }:
                switch ((await Palette.ShowAsync([new(Localizer.Get("msg.gitDepth.renameItem", "Rename…")) { Tag = "rename" }, new(Localizer.Get("msg.gitDepth.changeUrlItem", "Change URL…")) { Tag = "url" }, new(Localizer.Get("msg.gitDepth.remove", "Remove")) { Tag = "remove" }], remote.Name).ConfigureAwait(true))?.Tag)
                {
                    case "rename":
                        if (await AskNameAsync(Localizer.Get("msg.gitDepth.renameRemote", "Rename Remote"), Localizer.Format("msg.gitDepth.aNewNameFor", "A new name for {0}:", remote.Name), Localizer.Get("msg.gitDepth.rename", "Rename"), remote.Name) is { } newName)
                        {
                            await Repo.RenameRemoteAsync(remote.Name, newName).ConfigureAwait(true);
                        }

                        break;
                    case "url":
                        var change = Localizer.Get("msg.gitDepth.change", "Change");
                        if (await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.changeUrl", "Change URL"), Localizer.Format("msg.gitDepth.theUrlOf", "The URL of {0}:", remote.Name), [change, Localizer.Get("msg.gitDepth.cancel", "Cancel")]) { Input = remote.FetchUrl }).ConfigureAwait(true) is { Button: var changeButton, Input: { Length: > 0 } newUrl }
                            && changeButton == change)
                        {
                            await Repo.SetRemoteUrlAsync(remote.Name, newUrl.Trim()).ConfigureAwait(true);
                        }

                        break;
                    case "remove":
                        await Repo.RemoveRemoteAsync(remote.Name).ConfigureAwait(true);
                        break;
                }

                break;
        }

        await UpdateHasRemoteAsync(force: true).ConfigureAwait(true);
    });

    // ------------------------------------------------------------------ repositories

    /// <summary>Clones a repository, then opens its solution when it has one.</summary>
    public async Task CloneRepositoryAsync()
    {
        var next = Localizer.Get("msg.gitDepth.next", "Next");
        var cancel = Localizer.Get("msg.gitDepth.cancel", "Cancel");
        var url = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.cloneRepository", "Clone Repository"), Localizer.Get("msg.gitDepth.theRepositorysUrl", "The repository's URL:"), [next, cancel]) { Input = string.Empty }).ConfigureAwait(true);
        if (url.Button != next || url.Input is not { Length: > 0 } address)
        {
            return;
        }

        var name = Path.GetFileNameWithoutExtension(address.Trim().TrimEnd('/'));
        var parent = Solutions.Solution is { } solution ? Path.GetDirectoryName(solution.Directory)! : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos");
        var clone = Localizer.Get("msg.gitDepth.clone", "Clone");
        var target = await Dialogs.ShowAsync(new DialogRequest(Localizer.Get("msg.gitDepth.cloneRepository", "Clone Repository"), Localizer.Get("msg.gitDepth.cloneInto", "Clone into:"), [clone, cancel]) { Input = Path.Combine(parent, name) }).ConfigureAwait(true);
        if (target.Button != clone || target.Input is not { Length: > 0 } destination)
        {
            return;
        }

        try
        {
            StatusBar.ShowMessage(Localizer.Format("msg.gitDepth.cloning", "Cloning {0}…", address.Trim()));
            await Repo.CloneAsync(address.Trim(), destination.Trim(), CancellationToken.None).ConfigureAwait(true);
        }
        catch (GitException ex)
        {
            ReportGitError(ex);
            return;
        }
        finally
        {
            StatusBar.ClearMessage();
        }

        var solutions = Directory.EnumerateFiles(destination.Trim(), "*.sln*", SearchOption.TopDirectoryOnly).Where(f => f.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)).ToList();
        if (solutions.Count == 1)
        {
            await OpenSolutionAsync(solutions[0]).ConfigureAwait(true);
        }
        else
        {
            Workbench.Notifications.Info(solutions.Count == 0
                ? Localizer.Format("msg.gitDepth.clonedIntoItHasNoSolution", "Cloned into {0}. It has no solution at its root; open one with File → Open.", destination.Trim())
                : Localizer.Format("msg.gitDepth.clonedIntoOpenOneOfIts", "Cloned into {0}. Open one of its solutions with File → Open.", destination.Trim()));
        }
    }

    /// <summary>Creates a repository for the open solution's folder, with a .NET .gitignore.</summary>
    public async Task CreateRepositoryAsync()
    {
        if (Solutions.Solution is not { } solution)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.openASolutionFirst", "Open a solution first."), TimeSpan.FromSeconds(4));
            return;
        }

        var folder = solution.Directory;
        if (Repo.Root is not null)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.gitDepth.theSolutionIsAlreadyInA", "The solution is already in a git repository."), TimeSpan.FromSeconds(4));
            return;
        }

        try
        {
            await Repo.InitAsync(folder, CancellationToken.None).ConfigureAwait(true);
            await OpenRepositoryAsync(folder).ConfigureAwait(true);
            Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId);
        }
        catch (GitException ex)
        {
            ReportGitError(ex);
        }
    }

    /// <summary>Adds the Solution Explorer's selected file or folder to .gitignore.</summary>
    public Task AddToGitignoreAsync() =>
        Explorer.Selected?.Node.Path is { } path ? GitActionAsync(() => Git.ServiceFor(path).IgnoreAsync(path)) : Task.CompletedTask;

    public Task UpdateSubmodulesAsync() => GitActionAsync(() => Repo.UpdateSubmodulesAsync(), Localizer.Get("msg.gitDepth.updatingSubmodules", "Updating submodules…"));
}
