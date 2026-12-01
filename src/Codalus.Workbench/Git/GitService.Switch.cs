namespace Codalus.Workbench.Git;

/// <summary>
/// What a branch switch does with the uncommitted changes (the Checkout prompt, setting <c>git.switchWithChanges</c>), as
/// the classic IDE asks: bring them along, stash them first, or discard them.
/// </summary>
public enum GitSwitchChanges
{
    /// <summary>They stay in the work tree (<c>git switch</c>); a file the branch also changes fails the switch.</summary>
    Bring,

    /// <summary>
    /// They stay, merged three ways with the branch's version of a file both changed (<c>git switch --merge</c>): a file
    /// that doesn't merge cleanly is left with conflict markers to resolve.
    /// </summary>
    Merge,

    /// <summary>Stashed first, new files too (<c>git stash push --include-untracked</c>), so the branch starts clean.</summary>
    Stash,

    /// <summary>Overwritten with the branch's versions (<c>git switch --discard-changes</c>); new files are left alone.</summary>
    Discard,
}

/// <summary>
/// The uncommitted files a switch to a branch meets: how many there are (new ones too), and which of them the branch has
/// a different version of. Those can't simply come along: <see cref="Conflicts"/> are changed files git merges three ways
/// (<see cref="GitSwitchChanges.Merge"/>), <see cref="Untracked"/> are new files the branch has too, which only a stash moves
/// out of the way. Paths are relative to the repository, with <c>/</c>.
/// </summary>
public sealed record GitSwitchPreview(int Changes, IReadOnlyList<string> Conflicts, IReadOnlyList<string> Untracked)
{
    public static readonly GitSwitchPreview None = new(0, [], []);
}

public sealed partial class GitService
{
    /// <summary>
    /// What a switch to <paramref name="target"/> (a branch, <c>origin/x</c> for a remote one) would do to the uncommitted
    /// changes: the files the branch's commit has a different version of than HEAD (<c>git diff --name-only</c>), among
    /// those changed here. Nothing to meet on a clean tree or before the first commit.
    /// </summary>
    public async Task<GitSwitchPreview> PreviewSwitchAsync(string target, CancellationToken cancellationToken = default)
    {
        if (Status is not { Files.Count: > 0 } status)
        {
            return GitSwitchPreview.None;
        }

        if (status.Head is null)
        {
            return new GitSwitchPreview(status.Files.Count, [], []);
        }

        // The branch's name as a revision, then "--": a name that is also a file's isn't read as a path.
        var (_, output, _) = await GitAsync(["diff", "--name-only", "--no-renames", "-z", "HEAD", target, "--"], cancellationToken, readOnly: true).ConfigureAwait(false);
        var differing = output.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        var conflicts = new SortedSet<string>(StringComparer.Ordinal);
        var untracked = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in status.Files)
        {
            if (differing.Contains(file.RelativePath))
            {
                (file.IsUntracked ? untracked : conflicts).Add(file.RelativePath);
            }

            // A rename's old path is a change too: the branch may still change the file under it.
            if (file.OriginalPath is { } original && Path.GetRelativePath(status.Root, original).Replace('\\', '/') is var old && differing.Contains(old))
            {
                conflicts.Add(old);
            }
        }

        return new GitSwitchPreview(status.Files.Count, [.. conflicts], [.. untracked]);
    }

    /// <summary>
    /// Switches to a branch (a remote one gets a local tracking branch, as <see cref="SwitchAsync(GitBranch, CancellationToken)"/>),
    /// doing <paramref name="changes"/> with the uncommitted changes first. A stash is named <paramref name="stashMessage"/>;
    /// when the switch fails after it, the changes stay in that stash (the newest), and git's message says why.
    /// </summary>
    public async Task SwitchAsync(GitBranch branch, GitSwitchChanges changes, string? stashMessage = null, CancellationToken cancellationToken = default)
    {
        if (changes == GitSwitchChanges.Stash)
        {
            await StashAsync(stashMessage, includeUntracked: true, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        await MutateAsync(SwitchArguments(branch, changes), cancellationToken).ConfigureAwait(false);
    }

    internal static IReadOnlyList<string> SwitchArguments(GitBranch branch, GitSwitchChanges changes)
    {
        var arguments = new List<string> { "switch" };
        switch (changes)
        {
            case GitSwitchChanges.Merge:
                arguments.Add("--merge");
                break;
            case GitSwitchChanges.Discard:
                arguments.Add("--discard-changes");
                break;
        }

        if (branch.IsRemote)
        {
            arguments.Add("--track");
        }

        arguments.Add(branch.Name);
        return arguments;
    }
}
