using Codalus.Shell.ViewModels;
using Codalus.Workbench.Git;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Checkout with uncommitted changes, as the classic IDE asks (<c>Checkout 'x'</c>): bring them to the branch, stash them,
/// or discard them (force checkout). Each interactive switch comes here: the branch drop-down and a branch's menu, the
/// Switch Branch quick pick, a notification's Checkout, and a Common branch with all repositories shown (one question
/// for them all). Setting <c>git.switchWithChanges</c> can answer it with bring or stash instead; it still asks when a new
/// file is in the way, which only a stash moves, and discarding is only ever picked here.
/// </summary>
public sealed partial class ShellHost
{
    public const string SwitchWithChangesAsk = "ask";

    public const string SwitchWithChangesBring = "bring";

    public const string SwitchWithChangesStash = "stash";

    private const string SwitchBringId = "bring";

    private const string SwitchStashId = "stash";

    private const string SwitchDiscardId = "discard";

    /// <summary>The most files a note names before "and N more".</summary>
    private const int SwitchNoteFiles = 3;

    /// <summary>
    /// Switches <paramref name="git"/> to <paramref name="branch"/>, first asking what to do with the uncommitted changes
    /// when there are any. False when the question was cancelled (nothing ran).
    /// </summary>
    internal async Task<bool> SwitchWithChangesAsync(GitService git, GitBranch branch)
    {
        // During a merge or rebase git refuses the switch itself, with its own words; nothing to ask.
        if (git.Status is not { Files.Count: > 0, Operation: null })
        {
            await git.SwitchAsync(branch).ConfigureAwait(true);
            return true;
        }

        var name = LocalNameOf(branch);
        var preview = await git.PreviewSwitchAsync(RevisionOf(branch)).ConfigureAwait(true);
        if (await ChooseSwitchChangesAsync(name, [preview]).ConfigureAwait(true) is not { } choice)
        {
            return false;
        }

        await SwitchWithAsync(git, branch, name, choice, preview).ConfigureAwait(true);
        AfterSwitch(git, name, choice, preview);
        return true;
    }

    /// <summary>
    /// What to do with the changes before checking out <paramref name="name"/>, from the setting or the question: bring
    /// (each repository then merges when the branch changes its files too), stash or discard; null when cancelled.
    /// </summary>
    internal async Task<GitSwitchChanges?> ChooseSwitchChangesAsync(string name, IReadOnlyList<GitSwitchPreview> previews)
    {
        var untracked = previews.SelectMany(p => p.Untracked).ToList();
        var setting = Workbench.Settings.GetString(BuiltIns.SwitchWithChangesSetting, SwitchWithChangesAsk);
        if (setting == SwitchWithChangesStash)
        {
            return GitSwitchChanges.Stash;
        }

        if (setting == SwitchWithChangesBring && untracked.Count == 0)
        {
            return GitSwitchChanges.Bring;
        }

        var request = SwitchChangesQuestion(name, previews);
        var result = await Dialogs.ShowAsync(request).ConfigureAwait(true);
        if (result.Button != request.Buttons[0] || result.Checked.Count == 0)
        {
            return null;
        }

        return result.Checked[^1] switch
        {
            SwitchStashId => GitSwitchChanges.Stash,
            SwitchDiscardId => GitSwitchChanges.Discard,
            _ => GitSwitchChanges.Bring,
        };
    }

    /// <summary>The Checkout question (the smoke test's gallery shows it): bring, stash or discard, and Continue checkout first.</summary>
    internal static DialogRequest SwitchChangesQuestion(string name, IReadOnlyList<GitSwitchPreview> previews)
    {
        var changes = previews.Sum(p => p.Changes);
        var repositories = previews.Count(p => p.Changes > 0);
        var conflicts = previews.SelectMany(p => p.Conflicts).ToList();
        var untracked = previews.SelectMany(p => p.Untracked).ToList();
        var message = repositories > 1
            ? Localizer.Format("msg.gitSwitch.uncommittedInRepositories", "You have {0} uncommitted files in {1}. What do you want to do?", changes, Repositories(repositories))
            : changes == 1
                ? Localizer.Get("msg.gitSwitch.oneUncommitted", "You have 1 uncommitted file. What do you want to do?")
                : Localizer.Format("msg.gitSwitch.uncommitted", "You have {0} uncommitted files. What do you want to do?", changes);

        var bring = new DialogAlternative(SwitchBringId, Localizer.Format("msg.gitSwitch.bring", "Bring the changes to '{0}'", name), untracked.Count == 0)
        {
            Description = Localizer.Format("msg.gitSwitch.bringDescription", "Uncommitted changes will be available on '{0}' after the checkout.", name),
            Note = untracked.Count > 0
                ? Localizer.Format("msg.gitSwitch.newFilesInTheWay", "New files are in the way: '{0}' has {1} too, and git can't bring a new file over it. Stash the changes instead.", name, FileList(untracked))
                : conflicts.Count > 0
                    ? Localizer.Format("msg.gitSwitch.conflictsExpected", "Conflicts expected: '{0}' changes {1} too. They're merged, and what doesn't merge is left with conflict markers to resolve.", name, FileList(conflicts))
                    : Localizer.Get("msg.gitSwitch.noConflictsExpected", "No conflicts expected in checkout"),
            NoteIcon = untracked.Count > 0 || conflicts.Count > 0 ? "warning" : "check",
        };
        var stash = new DialogAlternative(SwitchStashId, Localizer.Get("msg.gitSwitch.stash", "Stash the changes"), untracked.Count > 0)
        {
            Description = Localizer.Get("msg.gitSwitch.stashDescription", "Uncommitted changes will get stashed. They won't get lost, and you can reapply them later from the stash list."),
        };
        var discard = new DialogAlternative(SwitchDiscardId, Localizer.Get("msg.gitSwitch.discard", "Discard changes (force checkout)"), false)
        {
            Description = Localizer.Get("msg.gitSwitch.discardDescription", "Uncommitted changes will get overwritten and permanently lost."),
            Note = untracked.Count > 0
                ? Localizer.Get("msg.gitSwitch.discardKeepsNewFiles", "New files are kept, so the ones in the way stop the checkout.")
                : null,
        };

        return new DialogRequest(
            Localizer.Format("msg.gitSwitch.title", "Checkout '{0}'", name),
            message,
            [Localizer.Get("msg.gitSwitch.continue", "Continue checkout"), Localizer.Get("msg.gitSwitch.cancel", "Cancel")])
        {
            Icon = "branch",
            Alternatives = [bring, stash, discard],
        };
    }

    /// <summary>
    /// Runs the switch with the choice for this repository: bring merges when the branch changes a file changed here; a
    /// failure after a stash says the changes are in it.
    /// </summary>
    internal static async Task SwitchWithAsync(GitService git, GitBranch branch, string name, GitSwitchChanges choice, GitSwitchPreview preview)
    {
        var changes = choice == GitSwitchChanges.Bring && preview.Conflicts.Count > 0 ? GitSwitchChanges.Merge : choice;
        if (preview.Changes == 0)
        {
            changes = GitSwitchChanges.Bring;
        }

        try
        {
            await git.SwitchAsync(branch, changes, Localizer.Format("msg.gitSwitch.stashMessage", "Before checking out {0}", name)).ConfigureAwait(true);
        }
        catch (GitException ex) when (changes == GitSwitchChanges.Stash && git.Status is { Files.Count: 0 })
        {
            throw new GitException(Localizer.Format("msg.gitSwitch.stashedButNotCheckedOut", "The changes were stashed, but {0} couldn't be checked out; they're in the newest stash.\n\n{1}", name, ex.Message), ex.ExitCode);
        }
    }

    /// <summary>What the checkout did with the changes: a stash in the status bar, conflicts from the merge as a warning.</summary>
    private void AfterSwitch(GitService git, string name, GitSwitchChanges choice, GitSwitchPreview preview)
    {
        if (choice == GitSwitchChanges.Stash)
        {
            StatusBar.ShowMessage(Localizer.Format("msg.gitSwitch.stashedAndCheckedOut", "Stashed the changes and checked out {0}.", name), TimeSpan.FromSeconds(5));
        }
        else if (choice == GitSwitchChanges.Bring && preview.Conflicts.Count > 0 && git.Status?.Conflicts.Count() is > 0 and var count)
        {
            Workbench.Notifications.Warning(count == 1
                ? Localizer.Format("msg.gitSwitch.checkedOutWithOneConflict", "Checked out {0}. 1 file has conflicts between your changes and the branch: resolve it in the Git Changes window.", name)
                : Localizer.Format("msg.gitSwitch.checkedOutWithConflicts", "Checked out {0}. {1} files have conflicts between your changes and the branch: resolve them in the Git Changes window.", name, count));
            Layout.ShowToolWindow(GitChangesViewModel.ToolWindowId);
        }
    }

    /// <summary>The local branch a switch lands on: a remote branch's name without its remote (<c>origin/x</c> → <c>x</c>).</summary>
    internal static string LocalNameOf(GitBranch branch) =>
        branch.IsRemote && branch.Name.IndexOf('/', StringComparison.Ordinal) is var slash and >= 0 ? branch.Name[(slash + 1)..] : branch.Name;

    /// <summary>The branch as a full ref, so a tag or file of the same name isn't read instead.</summary>
    private static string RevisionOf(GitBranch branch) => (branch.IsRemote ? "refs/remotes/" : "refs/heads/") + branch.Name;

    /// <summary>Files for a note: the first few in quotes, then how many more.</summary>
    private static string FileList(List<string> files)
    {
        var named = string.Join(", ", files.Take(SwitchNoteFiles).Select(f => "'" + f + "'"));
        return files.Count <= SwitchNoteFiles
            ? named
            : Localizer.Format("msg.gitSwitch.andMore", "{0} and {1} more", named, files.Count - SwitchNoteFiles);
    }
}
