using Codalus.Projects.Protocol;

namespace Codalus.Workbench.Projects;

public enum ExplorerNodeKind
{
    Solution,
    SolutionFolder,
    SolutionItem,
    Project,
    Folder,
    File,
    Dependencies,
    DependencyGroup,
    Dependency,
    Message,

    /// <summary>A type or member declared in a code file (under the file, from its language service's symbols).</summary>
    Member,

    /// <summary>A file a source generator made (under its analyzer); <see cref="ExplorerNode.Path"/> is its <c>codalus-generated</c> URI.</summary>
    GeneratedFile,
}

/// <summary>
/// A node of the Solution Explorer. <see cref="Id"/> is stable across rebuilds (it keeps expansion and selection);
/// <see cref="Path"/> is the file system path when the node has one.
/// </summary>
public sealed record ExplorerNode(string Id, ExplorerNodeKind Kind, string Name)
{
    public string? Path { get; init; }

    /// <summary>The project the node belongs to (for project, folder, file and dependency nodes).</summary>
    public string? ProjectPath { get; init; }

    /// <summary>A project the user unloaded (or a solution filter left out): shown dimmed, with Reload Project.</summary>
    public bool IsUnloaded { get; init; }

    /// <summary>The solution folder id, for solution folders.</summary>
    public string? SolutionFolderId { get; init; }

    /// <summary>A built-in icon name (see the shell's icon set).</summary>
    public string Icon { get; init; } = "file";

    /// <summary>Muted text after the name (a version, "loading…").</summary>
    public string? Detail { get; init; }

    public bool IsWarning { get; init; }

    /// <summary>A file outside the project folder, shown through a link.</summary>
    public bool IsLinked { get; init; }

    /// <summary>Show All Files: a file or folder on disk that isn't part of the project (shown dimmed, ADR 0033).</summary>
    public bool IsExcluded { get; init; }

    /// <summary>
    /// The folder view: a folder (or the workspace folder) whose contents aren't listed yet; the shell gives it a
    /// "Loading…" row, and lists it once it's expanded (M57).
    /// </summary>
    public bool IsUnlisted { get; init; }

    /// <summary>
    /// Shown dimmed: in the folder view and in Show All Files, a folder listed only when it's expanded
    /// (<c>node_modules</c>, <c>.vs</c>, <c>.idea</c>) and what is in it; a listing's cut row (M57).
    /// </summary>
    public bool IsMuted { get; init; }

    public IReadOnlyList<ExplorerNode> Children { get; init; } = [];

    /// <summary>For <see cref="ExplorerNodeKind.Member"/>: where it is declared (zero-based line and character).</summary>
    public (int Line, int Character)? Position { get; init; }
}

/// <summary>
/// What the Solution Explorer shows besides the projects' items (ADR 0033): with Show All Files, the files on disk of
/// each project (<see cref="DiskEntries"/>, by project path); in folder mode's folder view, the folders listed
/// (<see cref="FolderListings"/>).
/// </summary>
public sealed record ExplorerOptions
{
    public IReadOnlyDictionary<string, IReadOnlyList<DirectoryEntry>>? DiskEntries { get; init; }

    /// <summary>The folder view: each listed folder's listing, by folder (null: the solution view).</summary>
    public IReadOnlyDictionary<string, FolderListing>? FolderListings { get; init; }
}

/// <summary>
/// The folder view's listing of one folder (ADR 0033, M57): what is directly in it, and whether the build host cut it at
/// its limit. Each expanded folder is listed alone, so a change lists again only the folders it names.
/// </summary>
public sealed class FolderListing(IReadOnlyList<DirectoryEntry> entries, bool truncated, int? listed = null)
{
    private HashSet<string>? _folders;

    public IReadOnlyList<DirectoryEntry> Entries { get; } = entries;

    public bool Truncated { get; } = truncated;

    /// <summary>
    /// The entries the build host's listing took, which a cut row counts: this folder's own, or for a folder of the search
    /// box's listing of the whole workspace folder, that listing's.
    /// </summary>
    public int Listed { get; } = listed ?? entries.Count;

    /// <summary>Whether <paramref name="path"/> is a folder in this one (built on the first call: one thread at a time).</summary>
    public bool HasFolder(string path)
    {
        if (_folders is null)
        {
            var folders = new HashSet<string>(SolutionService.PathComparer);
            foreach (var entry in Entries)
            {
                if (entry.IsDirectory)
                {
                    folders.Add(entry.Path);
                }
            }

            _folders = folders;
        }

        return _folders.Contains(path);
    }

    /// <summary>
    /// A listing of the whole of <paramref name="root"/> (the search box's) as listings of each folder: every folder it
    /// went into has one, empty or not; a folder it didn't go into (<see cref="DirectoryEntry.Skipped"/>) has none. A cut
    /// listing says so at the workspace folder and in the folder it stopped in (its last entry's), counting the whole
    /// listing's entries; and the folders in it that have nothing in it have none, since it may have stopped before going
    /// into them (they show unlisted, not empty). The workspace folder's row counted its own entries, and those folders
    /// showed as empty ones (M57).
    /// </summary>
    public static Dictionary<string, FolderListing> FromTree(string root, IReadOnlyList<DirectoryEntry> entries, bool truncated)
    {
        root = System.IO.Path.TrimEndingDirectorySeparator(root);
        var children = new Dictionary<string, List<DirectoryEntry>>(SolutionService.PathComparer) { [root] = [] };
        foreach (var entry in entries)
        {
            if (entry.IsDirectory && !entry.Skipped)
            {
                children.TryAdd(entry.Path, []);
            }
        }

        foreach (var entry in entries)
        {
            if (System.IO.Path.GetDirectoryName(entry.Path) is { } parent && children.TryGetValue(parent, out var list))
            {
                list.Add(entry);
            }
        }

        var stoppedIn = truncated && entries.Count > 0 ? System.IO.Path.GetDirectoryName(entries[^1].Path) : null;
        var listings = new Dictionary<string, FolderListing>(SolutionService.PathComparer);
        foreach (var (folder, list) in children)
        {
            var isRoot = SolutionService.PathComparer.Equals(folder, root);
            if (truncated && list.Count == 0 && !isRoot)
            {
                continue;
            }

            var cut = truncated && (isRoot || SolutionService.PathComparer.Equals(folder, stoppedIn));
            listings[folder] = new FolderListing(list, cut, cut ? entries.Count : null);
        }

        return listings;
    }
}

/// <summary>
/// The projects' subtrees of a <see cref="SolutionTree"/> build, for the next one: a project's subtree is reused while its
/// solution entry is equal and its evaluation, compiler inputs and files on disk are the same instances (the solution
/// service replaces a project's only when it changes). A solution's projects evaluate one at a time, each a rebuild of
/// the tree, and building every project's folders, files and dependencies again for each cost a 300-project solution's
/// open 4.2 s of the UI thread. The entries are compared by value: the build host sends the whole solution again for
/// every change of the solution file, each entry a new instance (M56). Not thread-safe: one builder at a time.
/// </summary>
public sealed class SolutionTreeCache
{
    private Dictionary<string, Entry> _projects = new(SolutionService.PathComparer);
    private Dictionary<string, Entry> _built = new(SolutionService.PathComparer);

    // A project's files and folders, kept while its evaluation and disk listing stand: its design-time build's inputs
    // (each project's, as the open goes on) changed only its Dependencies, and a 5,000-file project's whole tree was
    // made again for each.
    private Dictionary<string, ContentsEntry> _contents = new(SolutionService.PathComparer);
    private Dictionary<string, ContentsEntry> _builtContents = new(SolutionService.PathComparer);

    private sealed record ContentsEntry(ProjectInfo Info, IReadOnlyList<DirectoryEntry>? Disk, IReadOnlyList<ExplorerNode> Nodes);

    private sealed record Entry(SolutionProjectInfo Project, ProjectInfo? Info, bool Trusted, CompilerInputsInfo? Inputs, IReadOnlyList<DirectoryEntry>? Disk, ExplorerNode Node);

    /// <summary>The projects whose subtrees the last build reused (tests).</summary>
    public int Reused { get; private set; }

    /// <summary>The projects whose files and folders the last build reused, their Dependencies made again (tests).</summary>
    public int ContentsReused { get; private set; }

    internal void Begin()
    {
        _built = new Dictionary<string, Entry>(SolutionService.PathComparer);
        _builtContents = new Dictionary<string, ContentsEntry>(SolutionService.PathComparer);
        Reused = 0;
        ContentsReused = 0;
    }

    internal ExplorerNode Project(SolutionProjectInfo project, ProjectInfo? info, bool trusted, CompilerInputsInfo? inputs, IReadOnlyList<DirectoryEntry>? disk)
    {
        if (_projects.TryGetValue(project.Path, out var cached) && cached.Project == project && ReferenceEquals(cached.Info, info)
            && cached.Trusted == trusted && ReferenceEquals(cached.Inputs, inputs) && ReferenceEquals(cached.Disk, disk))
        {
            Reused++;
            _built[project.Path] = cached;
            return cached.Node;
        }

        var entry = new Entry(project, info, trusted, inputs, disk, SolutionTree.Project(project, info, trusted, inputs, disk, Contents));
        _built[project.Path] = entry;
        return entry.Node;

        IReadOnlyList<ExplorerNode> Contents(ProjectInfo loaded, IReadOnlyList<DirectoryEntry>? listing)
        {
            if (_contents.TryGetValue(project.Path, out var kept) && ReferenceEquals(kept.Info, loaded) && ReferenceEquals(kept.Disk, listing))
            {
                ContentsReused++;
            }
            else
            {
                kept = new ContentsEntry(loaded, listing, SolutionTree.Contents(project.Path, loaded, listing));
            }

            _builtContents[project.Path] = kept;
            return kept.Nodes;
        }
    }

    /// <summary>Keeps the projects of this build only (a removed project's subtree goes with it).</summary>
    internal void End()
    {
        _projects = _built;
        _contents = _builtContents;
    }
}

/// <summary>
/// Derives the Solution Explorer tree from the build host's model (ADR 0004: presentation lives in the shell):
/// solution folders and items, projects with their folders and files, file nesting, linked files, and a
/// Dependencies node grouped per target framework when a project multi-targets.
/// </summary>
public static class SolutionTree
{
    private static readonly StringComparer s_names = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    /// The order of names in the tree, as the classic IDE's: case-insensitive with letters compared in lower case, so
    /// punctuation such as <c>_</c> comes before them (<c>_Imports.razor</c> before <c>App.razor</c>; an ordinal
    /// case-insensitive comparison upper-cases, which puts it after).
    /// </summary>
    internal static readonly StringComparer Order = new NameOrder();

    private sealed class NameOrder : StringComparer
    {
        public override int Compare(string? x, string? y)
        {
            if (x is null || y is null)
            {
                return x is null ? (y is null ? 0 : -1) : 1;
            }

            for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            {
                var difference = char.ToLowerInvariant(x[i]).CompareTo(char.ToLowerInvariant(y[i]));
                if (difference != 0)
                {
                    return difference;
                }
            }

            return x.Length != y.Length ? x.Length.CompareTo(y.Length) : string.CompareOrdinal(x, y);
        }

        public override bool Equals(string? x, string? y) => Compare(x, y) == 0;

        public override int GetHashCode(string obj) => obj.GetHashCode(StringComparison.Ordinal);
    }

    /// <summary>A project's folders that the classic IDE lists before the others, in this order.</summary>
    private static readonly string[] s_projectFoldersFirst = ["Properties", "My Project", "wwwroot"];

    /// <param name="cache">The projects' subtrees of the last build, reused for the projects whose inputs didn't change.</param>
    public static ExplorerNode Build(
        SolutionInfo solution,
        IReadOnlyDictionary<string, ProjectInfo> projects,
        IReadOnlyDictionary<string, CompilerInputsInfo>? compilerInputs = null,
        ExplorerOptions? options = null,
        SolutionTreeCache? cache = null)
    {
        if (solution.IsFolder && options?.FolderListings is { } listings)
        {
            return FolderView(solution, listings);
        }

        cache?.Begin();
        var folders = solution.Folders.ToDictionary(f => f.Id, StringComparer.Ordinal);
        IReadOnlyList<ExplorerNode> ChildrenOf(string? parent)
        {
            var nodes = new List<ExplorerNode>();
            foreach (var folder in solution.Folders.Where(f => f.Parent == parent).OrderBy(f => f.Name, Order))
            {
                nodes.Add(new ExplorerNode("sf:" + folder.Id, ExplorerNodeKind.SolutionFolder, folder.Name)
                {
                    SolutionFolderId = folder.Id,
                    Icon = "folder",
                    Children =
                    [
                        .. ChildrenOf(folder.Id),
                        .. folder.Files.OrderBy(System.IO.Path.GetFileName, Order).Select(file =>
                            new ExplorerNode("si:" + file, ExplorerNodeKind.SolutionItem, System.IO.Path.GetFileName(file)) { Path = file, Icon = "file" }),
                    ],
                });
            }

            foreach (var project in solution.Projects.Where(p => p.Parent == parent && (p.Parent is null || folders.ContainsKey(p.Parent))).OrderBy(p => p.Name, Order))
            {
                var info = projects.GetValueOrDefault(project.Path);
                var inputs = compilerInputs?.GetValueOrDefault(project.Path);
                var disk = options?.DiskEntries?.GetValueOrDefault(project.Path);
                nodes.Add(cache is null ? Project(project, info, solution.Trusted, inputs, disk) : cache.Project(project, info, solution.Trusted, inputs, disk));
            }

            return nodes;
        }

        var count = solution.Projects.Length;
        var root = new ExplorerNode("solution", ExplorerNodeKind.Solution, solution.IsFolder ? Localization.Localizer.Format("msg.solutionTree.folderRoot", "Folder '{0}'", solution.Name) : Localization.Localizer.Format("msg.solutionTree.solutionRoot", "Solution '{0}'", solution.Name))
        {
            Path = solution.Path,
            Icon = solution.IsFolder ? "folder" : "solution",
            Detail = solution.IsFolder
                ? (count == 1 ? Localization.Localizer.Get("msg.solutionTree.oneProjectLoaded", "(1 project loaded)") : Localization.Localizer.Format("msg.solutionTree.projectsLoaded", "({0} projects loaded)", count))
                : count == 1 ? Localization.Localizer.Get("msg.solutionTree.oneProject", "(1 project)") : Localization.Localizer.Format("msg.solutionTree.projects", "({0} projects)", count),
            Children = ChildrenOf(null),
        };
        cache?.End();
        return root;
    }

    /// <summary>The id suffix of a folder's row that says its listing was cut at the build host's limit.</summary>
    public const string CutSuffix = "|cut";

    /// <summary>
    /// Folder mode's folder view (ADR 0033): the folder's files and folders as they are on disk, project files marked
    /// (with "(not loaded)" until they are loaded). Nodes inside a loaded project know it. <paramref name="listings"/> has
    /// what is directly in each folder listed, by folder (the workspace folder's too); a folder without one is marked
    /// <see cref="ExplorerNode.IsUnlisted"/> (M57: each folder is listed once it's expanded), a folder the build host lists
    /// only on demand is dimmed with what is in it, and a listing cut at the build host's limit ends with a row that says so.
    /// </summary>
    public static ExplorerNode FolderView(SolutionInfo solution, IReadOnlyDictionary<string, FolderListing> listings)
    {
        var root = System.IO.Path.TrimEndingDirectorySeparator(solution.Directory);
        var loaded = solution.Projects.Select(p => p.Path).ToHashSet(SolutionService.PathComparer);

        // A node's project is, of the projects whose folder holds it, the one with the longest path (the first of those):
        // ranked once, and carried down the folders. Each node looked for it among every project, allocating for each: a
        // 300-project folder's 20,000 entries made 6 million comparisons, 2 s of the UI thread (M56).
        var byFolder = new Dictionary<string, (string Path, int Rank)>(SolutionService.PathComparer);
        foreach (var (path, rank) in solution.Projects.Select((p, i) => (p.Path, i)).OrderByDescending(p => p.Path.Length).ThenBy(p => p.i).Select((p, rank) => (p.Path, rank)))
        {
            byFolder.TryAdd(System.IO.Path.GetDirectoryName(path)!, (path, rank));
        }

        (string Path, int Rank)? Inside(string folder, (string Path, int Rank)? outer) =>
            byFolder.TryGetValue(folder, out var own) && (outer is null || own.Rank < outer.Value.Rank) ? own : outer;
        (string Path, int Rank)? rootOwner = null;
        for (var folder = root; !string.IsNullOrEmpty(folder); folder = System.IO.Path.GetDirectoryName(folder))
        {
            rootOwner = Inside(folder, rootOwner);
        }

        // owner: the project of what is in the folder; muted: the folder is one listed only on demand, or inside one.
        IReadOnlyList<ExplorerNode> NodesOf(string id, FolderListing listing, (string Path, int Rank)? owner, bool muted) =>
        [
            .. listing.Entries.Where(e => e.IsDirectory).OrderBy(e => System.IO.Path.GetFileName(e.Path), Order)
                .Select(e =>
                {
                    var inside = Inside(e.Path, owner);
                    var dimmed = muted || e.Skipped;
                    var own = listings.GetValueOrDefault(e.Path);
                    return new ExplorerNode("d:" + e.Path, ExplorerNodeKind.Folder, System.IO.Path.GetFileName(e.Path))
                    {
                        Path = e.Path,
                        ProjectPath = inside?.Path,
                        Icon = "folder",
                        IsMuted = dimmed,
                        IsUnlisted = own is null,
                        Children = own is null ? [] : NodesOf("d:" + e.Path, own, inside, dimmed),
                    };
                }),
            .. listing.Entries.Where(e => !e.IsDirectory).OrderBy(e => System.IO.Path.GetFileName(e.Path), Order)
                .Select(e =>
                {
                    var name = System.IO.Path.GetFileName(e.Path);
                    var isProject = IsProjectFile(name);
                    return new ExplorerNode("f:" + e.Path, ExplorerNodeKind.File, name)
                    {
                        Path = e.Path,
                        ProjectPath = isProject && loaded.Contains(e.Path) ? e.Path : owner?.Path,
                        Icon = isProject ? "project" : FileIcon(name),
                        Detail = isProject && !loaded.Contains(e.Path) ? Localization.Localizer.Get("msg.solutionTree.notLoaded", "(not loaded)") : null,
                        IsMuted = muted,
                    };
                }),
            .. listing.Truncated ? [CutRow(id, listing.Listed)] : Array.Empty<ExplorerNode>(),
        ];

        var count = solution.Projects.Length;
        var rootListing = listings.GetValueOrDefault(root);
        return new ExplorerNode("solution", ExplorerNodeKind.Solution, Localization.Localizer.Format("msg.solutionTree.folderRoot", "Folder '{0}'", solution.Name))
        {
            Path = solution.Path,
            Icon = "folder",
            Detail = count == 1 ? Localization.Localizer.Get("msg.solutionTree.oneProjectLoaded", "(1 project loaded)") : Localization.Localizer.Format("msg.solutionTree.projectsLoaded", "({0} projects loaded)", count),
            IsUnlisted = rootListing is null,
            Children = rootListing is null ? [] : NodesOf("solution", rootListing, rootOwner, muted: false),
        };
    }

    /// <summary>
    /// The row at the end of a folder whose listing the build host cut at its limit: what is past it isn't shown, so the
    /// folder looked complete, or empty below (M57).
    /// </summary>
    private static ExplorerNode CutRow(string id, int entries) =>
        new(id + CutSuffix, ExplorerNodeKind.Message, Localization.Localizer.Format("msg.solutionTree.listingCut", "Only the first {0} entries are shown. Find the others with Find in Files or the terminal.", entries.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)))
        {
            Icon = "dot",
            IsMuted = true,
        };

    /// <summary>A project file (<c>.csproj</c>, <c>.fsproj</c>, <c>.vbproj</c>).</summary>
    public static bool IsProjectFile(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".csproj" or ".fsproj" or ".vbproj";

    /// <summary>A solution file (<c>.sln</c>, <c>.slnx</c>, <c>.slnf</c>).</summary>
    public static bool IsSolutionFile(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".sln" or ".slnx" or ".slnf";

    /// <summary>A file that opens as a solution: a solution (<c>.sln</c>, <c>.slnx</c>, <c>.slnf</c>) or a project.</summary>
    public static bool IsSolutionOrProjectFile(string path) =>
        IsProjectFile(path) || System.IO.Path.GetExtension(path).ToLowerInvariant() is ".sln" or ".slnx" or ".slnf" or ".sqlproj" or ".dcproj";

    public static ExplorerNode Project(SolutionProjectInfo entry, ProjectInfo? info, bool trusted, CompilerInputsInfo? inputs = null, IReadOnlyList<DirectoryEntry>? disk = null) =>
        Project(entry, info, trusted, inputs, disk, null);

    /// <summary>As <see cref="Project(SolutionProjectInfo, ProjectInfo?, bool, CompilerInputsInfo?, IReadOnlyList{DirectoryEntry}?)"/>, its files from <paramref name="contents"/> (<see cref="SolutionTreeCache"/>).</summary>
    internal static ExplorerNode Project(SolutionProjectInfo entry, ProjectInfo? info, bool trusted, CompilerInputsInfo? inputs, IReadOnlyList<DirectoryEntry>? disk,
        Func<ProjectInfo, IReadOnlyList<DirectoryEntry>?, IReadOnlyList<ExplorerNode>>? contents)
    {
        var node = new ExplorerNode("p:" + entry.Path, ExplorerNodeKind.Project, entry.Name)
        {
            Path = entry.Path,
            ProjectPath = entry.Path,
            Icon = "project",
        };

        if (info is null)
        {
            return node with { Detail = trusted ? Localization.Localizer.Get("msg.solutionTree.loading", "(loading…)") : Localization.Localizer.Get("msg.solutionTree.notLoadedUntrusted", "(not loaded: untrusted folder)") };
        }

        if (info.State == ProjectStates.Unloaded)
        {
            return node with { Detail = Localization.Localizer.Get("msg.solutionTree.unloaded", "(unloaded)"), IsUnloaded = true };
        }

        if (info.State != ProjectStates.Loaded)
        {
            var detail = info.State switch
            {
                ProjectStates.Missing => Localization.Localizer.Get("msg.solutionTree.missing", "(missing)"),
                ProjectStates.Unsupported => Localization.Localizer.Get("msg.solutionTree.unsupported", "(unsupported)"),
                ProjectStates.Untrusted => Localization.Localizer.Get("msg.solutionTree.notLoadedUntrusted", "(not loaded: untrusted folder)"),
                _ => Localization.Localizer.Get("msg.solutionTree.loadFailed", "(load failed)"),
            };
            return node with
            {
                Detail = detail,
                IsWarning = true,
                Children = info.Error is { } error ? [new ExplorerNode(node.Id + "|error", ExplorerNodeKind.Message, error) { Icon = "warning", IsWarning = true, ProjectPath = entry.Path }] : [],
            };
        }

        var dependencies = Dependencies(entry.Path, info, inputs);

        // A non-SDK-style project (M43a) says so; one that needs the classic IDE's targets says why it doesn't build.
        ExplorerNode[] cannotBuild = info.CannotBuildReason is { } reason
            ? [new ExplorerNode(node.Id + "|cannotBuild", ExplorerNodeKind.Message, reason) { Icon = "warning", IsWarning = true, ProjectPath = entry.Path }]
            : [];
        return node with
        {
            Detail = info.CannotBuildReason is not null ? Localization.Localizer.Get("msg.solutionTree.nonSdkStyleCannotBuild", "(non-SDK-style, can't build here)")
                : info.IsNonSdkStyle ? Localization.Localizer.Get("msg.solutionTree.nonSdkStyle", "(non-SDK-style)")
                : info.TargetFrameworks.Length > 1 ? string.Join(", ", info.TargetFrameworks) : null,
            IsWarning = info.CannotBuildReason is not null,
            Children = [.. cannotBuild, .. dependencies is null ? [] : new[] { dependencies }, .. contents is null ? Contents(entry.Path, info, disk) : contents(info, disk)],
        };
    }

    // ------------------------------------------------------------------ files

    private sealed class FolderBuilder(string path, string name, bool excluded = false)
    {
        public string Path { get; } = path;

        public string Name { get; } = name;

        /// <summary>Only on disk (Show All Files): no item is in it.</summary>
        public bool Excluded { get; } = excluded;

        public Dictionary<string, FolderBuilder> Folders { get; } = new(s_names);

        public List<FileEntry> Files { get; } = [];

        /// <summary>F# projects: the compile order of its first compiled file (<see cref="int.MaxValue"/>: none).</summary>
        public int Order { get; set; } = int.MaxValue;
    }

    private sealed record FileEntry(string Name, string FullPath, string? DependentUpon, bool Linked, bool Excluded = false, int Order = int.MaxValue);

    /// <summary>Whether a project's items show in their compile order rather than by name (F#, M36).</summary>
    public static bool IsOrdered(string projectPath) => projectPath.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether <paramref name="folder"/>, below <paramref name="root"/>, is or is in a folder the build host lists only
    /// when asked (<see cref="DirectoryEntry.Skipped"/>: <c>node_modules</c>, <c>.vs</c>, <c>.idea</c>): Show All Files
    /// goes into one only once it's expanded, even when it holds items (a plain SDK project's default globs take all of
    /// node_modules), as the folder view does (M57).
    /// </summary>
    public static bool IsInOnDemandFolder(string folder, string root)
    {
        var below = Below(root);
        if (!IsBelow(folder, below))
        {
            return false;
        }

        foreach (var segment in folder[below.Length..].Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar))
        {
            if (IsOnDemandName(segment))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>A folder's name the build host lists only when asked: <c>node_modules</c>, <c>.vs</c>, <c>.idea</c>.</summary>
    private static bool IsOnDemandName(string name) =>
        name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || name.Equals(".vs", StringComparison.OrdinalIgnoreCase)
        || name.Equals(".idea", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The folders of a project's tree that hold its items, with the project's own folder: Show All Files lists what is
    /// on disk in these, and in a folder that isn't in the project only once it's expanded, as the classic IDE does (M56).
    /// </summary>
    public static IReadOnlySet<string> ItemFolders(string projectPath, ProjectInfo info)
    {
        var projectDirectory = System.IO.Path.GetDirectoryName(projectPath)!;
        var below = Below(projectDirectory);
        var folders = new HashSet<string>(SolutionService.PathComparer) { projectDirectory };
        foreach (var item in info.Items)
        {
            if (SolutionService.PathComparer.Equals(item.Path, projectPath))
            {
                continue;
            }

            var segments = DisplaySegments(item, projectDirectory, IsBelow(item.Path, below));
            var folder = projectDirectory;
            for (var i = 0; i < (IsFolderItem(item) ? segments.Length : segments.Length - 1); i++)
            {
                folder = System.IO.Path.Combine(folder, segments[i]);
                folders.Add(folder);
            }
        }

        return folders;
    }

    /// <summary>Where an item shows under its project, folder by folder: its link, its path in the project's folder, or (outside it) its name.</summary>
    private static string[] DisplaySegments(ProjectItemInfo item, string projectDirectory, bool inside) =>
        (item.Link ?? (inside ? System.IO.Path.GetRelativePath(projectDirectory, item.Path) : System.IO.Path.GetFileName(item.Path)))
        .Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);

    private static bool IsFolderItem(ProjectItemInfo item) => item.Kind.Equals("Folder", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Folders and files of a project, with nesting applied. With <paramref name="disk"/> (Show All Files), files and
    /// folders on disk that aren't items are added, marked <see cref="ExplorerNode.IsExcluded"/>.
    /// </summary>
    public static IReadOnlyList<ExplorerNode> Contents(string projectPath, ProjectInfo info, IReadOnlyList<DirectoryEntry>? disk = null)
    {
        var projectDirectory = System.IO.Path.GetDirectoryName(projectPath)!;
        var below = Below(projectDirectory);
        var root = new FolderBuilder(projectDirectory, string.Empty);
        var seen = new HashSet<string>(SolutionService.PathComparer);
        var ordered = IsOrdered(projectPath);
        var index = -1;
        foreach (var item in info.Items)
        {
            index++;
            if (SolutionService.PathComparer.Equals(item.Path, projectPath))
            {
                continue;
            }

            var inside = IsBelow(item.Path, below);
            var segments = DisplaySegments(item, projectDirectory, inside);
            if (segments.Length == 0)
            {
                continue;
            }

            var folder = root;
            var isFolderItem = IsFolderItem(item);
            var folderSegments = isFolderItem ? segments.Length : segments.Length - 1;
            // F#: compiled files keep the project's order (the compile order); folders sit where their first one does.
            var order = ordered && item.Kind.Equals("Compile", StringComparison.OrdinalIgnoreCase) ? index : int.MaxValue;
            for (var i = 0; i < folderSegments; i++)
            {
                if (!folder.Folders.TryGetValue(segments[i], out var child))
                {
                    child = new FolderBuilder(System.IO.Path.Combine(folder.Path, segments[i]), segments[i]);
                    folder.Folders[segments[i]] = child;
                }

                folder = child;
                folder.Order = Math.Min(folder.Order, order);
            }

            if (!isFolderItem && seen.Add(item.Path))
            {
                folder.Files.Add(new FileEntry(segments[^1], item.Path, item.DependentUpon, !inside || item.Link is not null, Order: order));
            }
        }

        foreach (var entry in disk ?? [])
        {
            if (SolutionService.PathComparer.Equals(entry.Path, projectPath) || !IsBelow(entry.Path, below) || (!entry.IsDirectory && seen.Contains(entry.Path)))
            {
                continue;
            }

            var segments = System.IO.Path.GetRelativePath(projectDirectory, entry.Path).Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
            var folder = root;
            for (var i = 0; i < (entry.IsDirectory ? segments.Length : segments.Length - 1); i++)
            {
                if (!folder.Folders.TryGetValue(segments[i], out var child))
                {
                    child = new FolderBuilder(System.IO.Path.Combine(folder.Path, segments[i]), segments[i], excluded: true);
                    folder.Folders[segments[i]] = child;
                }

                folder = child;
            }

            if (!entry.IsDirectory && seen.Add(entry.Path))
            {
                folder.Files.Add(new FileEntry(segments[^1], entry.Path, null, Linked: false, Excluded: true));
            }
        }

        return Build(root, projectPath, mutesOnDemand: disk is not null, muted: false);
    }

    /// <summary>
    /// A folder's nodes. With <paramref name="mutesOnDemand"/> (Show All Files), <c>node_modules</c>, <c>.vs</c> and
    /// <c>.idea</c> show dimmed with what is in them, as in the folder view, even when they hold items: a plain SDK
    /// project's default globs take all of <c>node_modules</c>, which showed at full strength (M57).
    /// </summary>
    private static List<ExplorerNode> Build(FolderBuilder folder, string projectPath, bool mutesOnDemand, bool muted)
    {
        var nodes = new List<(int Order, ExplorerNode Node)>();
        // At the project's root, Properties (My Project) and wwwroot come first, then the other folders by name.
        var atRoot = folder.Name.Length == 0;
        int First(FolderBuilder f) => atRoot && Array.FindIndex(s_projectFoldersFirst, n => s_names.Equals(n, f.Name)) is >= 0 and var at ? at : s_projectFoldersFirst.Length;
        foreach (var child in folder.Folders.Values.OrderBy(First).ThenBy(f => f.Name, Order))
        {
            var childMuted = muted || (mutesOnDemand && IsOnDemandName(child.Name));
            nodes.Add((child.Order, new ExplorerNode("d:" + child.Path, ExplorerNodeKind.Folder, child.Name)
            {
                Path = child.Path,
                ProjectPath = projectPath,
                Icon = "folder",
                IsExcluded = child.Excluded,
                IsMuted = childMuted,
                Children = Build(child, projectPath, mutesOnDemand, childMuted),
            }));
        }

        // Nesting: each file finds its parent among its siblings; files without a parent are roots. The files nested under
        // each are grouped once: each file looked for them among all its siblings, F² lookups for a folder of F files (a
        // folder of 20,000 files took 16 s, M56).
        var names = folder.Files.Select(f => f.Name).ToHashSet(s_names);
        var parentOf = folder.Files.GroupBy(f => f.Name, s_names).ToDictionary(g => g.Key, g => NestParent(g.Key, names, g.First().DependentUpon), s_names);
        var nested = folder.Files.Where(f => parentOf[f.Name] is not null)
            .GroupBy(f => parentOf[f.Name]!, s_names)
            .ToDictionary(g => g.Key, g => g.OrderBy(f => f.Name, Order).ToList(), s_names);
        ExplorerNode File(FileEntry file) =>
            new("f:" + file.FullPath, ExplorerNodeKind.File, file.Name)
            {
                Path = file.FullPath,
                ProjectPath = projectPath,
                Icon = FileIcon(file.Name),
                IsLinked = file.Linked,
                IsExcluded = file.Excluded,
                IsMuted = muted,
                Children = nested.TryGetValue(file.Name, out var children) ? [.. children.Select(File)] : [],
            };

        nodes.AddRange(folder.Files.Where(f => parentOf[f.Name] is null).OrderBy(f => f.Name, Order).Select(f => (f.Order, File(f))));

        // By name, folders first; in an F# project, compiled files and the folders holding them first, in compile order.
        // (OrderBy is stable, so the rest keep their order by name.)
        return [.. nodes.OrderBy(n => n.Order).ThenBy(n => n.Order == int.MaxValue && n.Node.Kind != ExplorerNodeKind.Folder ? 1 : 0).Select(n => n.Node)];
    }

    /// <summary>
    /// The sibling a file nests under, or null. <c>DependentUpon</c> wins; then the rules the classic IDE applies by
    /// default: an added extension (<c>View.xaml.cs</c> → <c>View.xaml</c>) and a path segment
    /// (<c>appsettings.Development.json</c> → <c>appsettings.json</c>, <c>Form.Designer.cs</c> → <c>Form.cs</c>).
    /// </summary>
    public static string? NestParent(string name, IReadOnlySet<string> siblings, string? dependentUpon)
    {
        if (dependentUpon is { Length: > 0 })
        {
            var parent = dependentUpon[(dependentUpon.LastIndexOfAny(['\\', '/']) + 1)..];
            return !s_names.Equals(parent, name) && siblings.Contains(parent) ? parent : null;
        }

        // An F# signature file nests under its implementation (Shapes.fsi → Shapes.fs).
        var withoutLast = System.IO.Path.GetFileNameWithoutExtension(name);
        if (System.IO.Path.GetExtension(name).Equals(".fsi", StringComparison.OrdinalIgnoreCase) && siblings.Contains(withoutLast + ".fs"))
        {
            return withoutLast + ".fs";
        }

        // Added extension: strip the last extension.
        if (System.IO.Path.HasExtension(withoutLast) && siblings.Contains(withoutLast))
        {
            return withoutLast;
        }

        // Path segment: remove the second-to-last segment, keeping the extension.
        var extension = System.IO.Path.GetExtension(name);
        var segmentBase = System.IO.Path.GetFileNameWithoutExtension(withoutLast);
        if (System.IO.Path.HasExtension(withoutLast) && segmentBase.Length > 0)
        {
            var candidate = segmentBase + extension;
            if (!s_names.Equals(candidate, name) && siblings.Contains(candidate))
            {
                return candidate;
            }
        }

        // Windows Forms and resources (M40a): a form's Form1.resx under Form1.cs, and a strongly typed resource class
        // (Resources.Designer.cs) or settings class under the .resx or .settings it comes from.
        if (extension.Equals(".resx", StringComparison.OrdinalIgnoreCase) && !System.IO.Path.HasExtension(withoutLast))
        {
            foreach (var code in new[] { withoutLast + ".cs", withoutLast + ".vb" })
            {
                if (siblings.Contains(code))
                {
                    return code;
                }
            }
        }

        if (System.IO.Path.GetExtension(withoutLast).Equals(".Designer", StringComparison.OrdinalIgnoreCase) && segmentBase.Length > 0)
        {
            foreach (var source in new[] { segmentBase + ".resx", segmentBase + ".settings" })
            {
                if (siblings.Contains(source))
                {
                    return source;
                }
            }
        }

        return null;
    }

    private static string FileIcon(string name) => System.IO.Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".cs" or ".fs" or ".fsi" or ".fsx" or ".vb" or ".razor" or ".xaml" or ".axaml" or ".cshtml" or ".ts" or ".js" => "file-code",
        ".json" or ".xml" or ".resx" or ".config" or ".props" or ".targets" or ".yml" or ".yaml" => "file-data",
        _ => "file",
    };

    /// <summary>The <c>/analyzer:</c> arguments of a compiler command line (paths may be quoted, several per argument).</summary>
    public static IReadOnlyList<string> AnalyzerPaths(IEnumerable<string> arguments) =>
        [.. CompilerInputsInfo.AnalyzerPaths(arguments).Distinct(SolutionService.PathComparer)];

    /// <summary>A folder's path with a separator at its end, for <see cref="IsBelow"/> (made once for a loop).</summary>
    private static string Below(string directory) => System.IO.Path.TrimEndingDirectorySeparator(directory) + System.IO.Path.DirectorySeparatorChar;

    /// <summary>Whether <paramref name="path"/> is under the folder of <paramref name="below"/> (<see cref="Below"/>).</summary>
    private static bool IsBelow(string path, string below) =>
        path.StartsWith(below, SolutionService.PathComparer == StringComparer.OrdinalIgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    // ------------------------------------------------------------------ dependencies

    /// <summary>The most nodes of transitive packages a project's Dependencies node holds (a package graph can be large).</summary>
    public const int TransitiveLimit = 2000;

    /// <summary>
    /// The Dependencies node. Analyzers come from the design-time build of the active target framework. A package shows
    /// the packages it depends on under it, and theirs under them (from the assets file, <see cref="ProjectInfo.Packages"/>),
    /// up to <see cref="TransitiveLimit"/> nodes for the project.
    /// </summary>
    private static ExplorerNode? Dependencies(string projectPath, ProjectInfo info, CompilerInputsInfo? inputs)
    {
        if (info.References.Length == 0 && info.TargetFrameworks.Length == 0)
        {
            return null;
        }

        var id = "deps:" + projectPath;
        var analyzers = inputs is { State: CompilerInputStates.Ok } ? AnalyzerPaths(inputs.Arguments) : [];

        // Which analyzers are missing comes with the inputs from the build host, which owns the disk: a File.Exists for each
        // here cost a 300-project solution 6,000 checks on the UI thread for each build of the tree (M56).
        var missing = new HashSet<string>(inputs?.MissingAnalyzers ?? [], SolutionService.PathComparer);
        var graph = info.Packages
            .GroupBy(p => (p.TargetFramework, p.Name), PackageKey.Comparer)
            .ToDictionary(g => g.Key, g => g.First(), PackageKey.Comparer);
        var budget = TransitiveLimit;
        IReadOnlyList<ExplorerNode> Transitive(string parentId, string framework, string package, PackageChain ancestors)
        {
            if (!graph.TryGetValue((framework, package), out var node) || node.Dependencies.Length == 0)
            {
                return [];
            }

            var children = new List<ExplorerNode>();
            foreach (var dependency in node.Dependencies.Order(s_names))
            {
                if (ancestors.Contains(dependency))
                {
                    continue; // a cycle
                }

                if (budget-- <= 0)
                {
                    break;
                }

                var version = graph.TryGetValue((framework, dependency), out var resolved) ? resolved.Version : null;
                var childId = parentId + "|" + dependency;
                children.Add(new ExplorerNode(childId, ExplorerNodeKind.Dependency, dependency)
                {
                    ProjectPath = projectPath,
                    Icon = "package",
                    Detail = version is null ? null : $"({version})",
                    Children = Transitive(childId, framework, dependency, ancestors.With(dependency)),
                });
            }

            return children;
        }

        IReadOnlyList<ExplorerNode> Groups(string prefix, IEnumerable<ReferenceInfo> references, bool withAnalyzers)
        {
            var list = references.ToList();
            if (withAnalyzers)
            {
                list.AddRange(analyzers.Select(a => new ReferenceInfo(ReferenceKinds.Analyzer, System.IO.Path.GetFileNameWithoutExtension(a), null, a, inputs!.TargetFramework, !missing.Contains(a))));
            }

            var groups = new List<ExplorerNode>();
            foreach (var (kind, title, icon) in new[]
                     {
                         (ReferenceKinds.Framework, Localization.Localizer.Get("msg.solutionTree.frameworks", "Frameworks"), "layout"),
                         (ReferenceKinds.Package, Localization.Localizer.Get("msg.solutionTree.packages", "Packages"), "package"),
                         (ReferenceKinds.Project, Localization.Localizer.Get("msg.solutionTree.projectsGroup", "Projects"), "project"),
                         (ReferenceKinds.Assembly, Localization.Localizer.Get("msg.solutionTree.assemblies", "Assemblies"), "link"),
                         (ReferenceKinds.Analyzer, Localization.Localizer.Get("msg.solutionTree.analyzers", "Analyzers"), "file-code"),
                     })
            {
                var members = list.Where(r => r.Kind == kind).OrderBy(r => r.Name, s_names).ToList();
                if (members.Count == 0)
                {
                    continue;
                }

                var unresolved = members.Any(m => !m.Resolved);
                groups.Add(new ExplorerNode($"{prefix}|{kind}", ExplorerNodeKind.DependencyGroup, title)
                {
                    ProjectPath = projectPath,
                    Icon = icon,
                    IsWarning = unresolved,
                    Children = [.. members.Select(m => new ExplorerNode($"{prefix}|{kind}|{m.Name}", ExplorerNodeKind.Dependency, m.Name)
                    {
                        ProjectPath = projectPath,
                        Path = m.Path,
                        Icon = icon,
                        Detail = m.Version is null ? null : $"({m.Version})",
                        IsWarning = !m.Resolved,
                        Children = kind == ReferenceKinds.Package ? Transitive($"{prefix}|{kind}|{m.Name}", m.TargetFramework, m.Name, PackageChain.Of(m.Name)) : [],
                    })],
                });
            }

            return groups;
        }

        var notRestored = !info.Restored && info.References.Any(r => r.Kind == ReferenceKinds.Package);
        IReadOnlyList<ExplorerNode> children = info.TargetFrameworks.Length > 1
            ? [.. info.TargetFrameworks.Select(tfm => new ExplorerNode($"{id}|{tfm}", ExplorerNodeKind.DependencyGroup, tfm)
            {
                ProjectPath = projectPath,
                Icon = "layout",
                Children = Groups($"{id}|{tfm}", info.References.Where(r => r.TargetFramework == tfm), string.Equals(inputs?.TargetFramework, tfm, StringComparison.OrdinalIgnoreCase)),
            })]
            : Groups(id, info.References, withAnalyzers: true);
        return new ExplorerNode(id, ExplorerNodeKind.Dependencies, Localization.Localizer.Get("msg.solutionTree.dependencies", "Dependencies"))
        {
            ProjectPath = projectPath,
            Icon = "link",
            IsWarning = notRestored || info.References.Any(r => !r.Resolved),
            Detail = notRestored ? Localization.Localizer.Get("msg.solutionTree.notRestored", "(not restored)") : null,
            Children = children,
        };
    }
}

/// <summary>The packages on the way to a transitive package (a cycle guard): small, so a list.</summary>
internal readonly record struct PackageChain(IReadOnlyList<string> Items)
{
    public static PackageChain Of(string item) => new([item]);

    public bool Contains(string item) => Items.Contains(item, StringComparer.OrdinalIgnoreCase);

    public PackageChain With(string item) => new([.. Items, item]);
}

/// <summary>
/// A package of a project's graph: its framework, exactly, and its name, whatever its case (NuGet's ids aren't
/// case-sensitive), compared without a lowered copy of the name for each lookup.
/// </summary>
internal static class PackageKey
{
    public static IEqualityComparer<(string TargetFramework, string Name)> Comparer { get; } = new KeyComparer();

    private sealed class KeyComparer : IEqualityComparer<(string TargetFramework, string Name)>
    {
        public bool Equals((string TargetFramework, string Name) x, (string TargetFramework, string Name) y) =>
            string.Equals(x.TargetFramework, y.TargetFramework, StringComparison.Ordinal) && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string TargetFramework, string Name) obj) =>
            HashCode.Combine(StringComparer.Ordinal.GetHashCode(obj.TargetFramework), StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
    }
}
