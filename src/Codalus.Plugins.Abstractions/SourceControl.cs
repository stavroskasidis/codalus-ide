namespace Codalus.Plugins;

/// <summary>A file a source control provider lists: its path and status (<c>M</c>odified, <c>A</c>dded, <c>D</c>eleted, <c>?</c> untracked…).</summary>
/// <param name="Path">The file's full path.</param>
/// <param name="Status">One or two letters, as the provider's tool shows them.</param>
/// <param name="Tooltip">More about the change, shown on hover.</param>
public sealed record SourceControlResource(string Path, string Status, string? Tooltip = null);

/// <summary>A group of a provider's files: "Changes", "Staged", "Conflicts"…</summary>
/// <param name="Id">The group's id.</param>
/// <param name="Label">What the user sees.</param>
/// <param name="Resources">Its files.</param>
public sealed record SourceControlGroup(string Id, string Label, IReadOnlyList<SourceControlResource> Resources);

/// <summary>What a provider shows: its groups, and its commit box's hint and button.</summary>
/// <param name="Groups">The groups, in order.</param>
public sealed record SourceControlState(IReadOnlyList<SourceControlGroup> Groups)
{
    /// <summary>The commit box's hint ("Message (Ctrl+Enter to commit)").</summary>
    public string? InputPlaceholder { get; init; }

    /// <summary>The commit button's label ("Commit", "Submit", "Check In").</summary>
    public string? AcceptLabel { get; init; }

    /// <summary>A short status (the branch, a changelist).</summary>
    public string? Status { get; init; }
}

/// <summary>
/// A source control system a plugin provides (API 1.0, M22a): Mercurial, Perforce, Subversion. The Source Control
/// Providers window shows its state (<see cref="ISourceControl.Update"/>); its commit box calls
/// <see cref="AcceptAsync"/>, and opening a file compares it with <see cref="GetOriginalAsync"/>. Git is built in.
/// Since API 1.3.0 a file's menu there is the manifest's menu location <c>sourceControl/resource</c>: its commands get the
/// file's path, its group's id and the provider's id, and its when-clauses read <c>scmProvider</c>, <c>scmResourceGroup</c>
/// and <c>scmResourceStatus</c>.
/// </summary>
public interface ISourceControlProvider
{
    /// <summary>Commits (submits, checks in) with the commit box's message.</summary>
    Task AcceptAsync(string message, CancellationToken cancellationToken);

    /// <summary>The file as the repository has it (to compare with); null when it's new.</summary>
    Task<string?> GetOriginalAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// The user started editing read-only files under the provider's root (since API 1.6.0): a system that keeps files
    /// read-only until they're checked out checks them out here, asking the user first if it should. The editor goes on
    /// taking the user's typing while this runs. The default leaves it to the IDE, which says the file is read-only and
    /// offers to make it writable.
    /// </summary>
    Task<ReadOnlyEditAnswer> PrepareEditAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        Task.FromResult(ReadOnlyEditAnswer.Default);

    /// <summary>
    /// The user is saving read-only files under the provider's root (since API 1.6.0): check them out, or say to save
    /// elsewhere or not at all. The default leaves it to the IDE, which asks whether to overwrite the file or save it
    /// elsewhere.
    /// </summary>
    Task<ReadOnlySaveAnswer> PrepareSaveAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        Task.FromResult(ReadOnlySaveAnswer.Default);
}

/// <summary>What a provider did when the user started editing read-only files (since API 1.6.0).</summary>
public enum ReadOnlyEditAnswer
{
    /// <summary>Nothing: the IDE says the file is read-only and offers to make it writable.</summary>
    Default,

    /// <summary>The files are writable now (checked out).</summary>
    Writable,

    /// <summary>They stay read-only and the user's edits stay in the editor: saving asks again.</summary>
    InMemory,

    /// <summary>They stay read-only and can't be edited: the IDE takes the edits back and the editor stops taking input.</summary>
    Refused,
}

/// <summary>What a provider did when the user saved read-only files (since API 1.6.0).</summary>
public enum ReadOnlySaveAnswer
{
    /// <summary>Nothing: the IDE asks whether to overwrite the file or save it elsewhere.</summary>
    Default,

    /// <summary>The files are writable now (checked out): the save goes on.</summary>
    Writable,

    /// <summary>Save elsewhere: the IDE asks where.</summary>
    SaveAs,

    /// <summary>Don't save.</summary>
    Cancel,
}

/// <summary>Source control providers (API 1.0, M22a).</summary>
public interface ISourceControl
{
    /// <summary>Provides source control as <paramref name="id"/> for the folder <paramref name="root"/> until disposed.</summary>
    IDisposable RegisterProvider(string id, string label, string root, ISourceControlProvider provider);

    /// <summary>What the provider shows now.</summary>
    void Update(string id, SourceControlState state);
}
