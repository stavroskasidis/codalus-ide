using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Codalus.LanguageServices.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using RoslynDiagnostic = Microsoft.CodeAnalysis.Diagnostic;
using RoslynSeverity = Microsoft.CodeAnalysis.DiagnosticSeverity;
using Diagnostic = Codalus.LanguageServices.Protocol.Diagnostic;
using DiagnosticSeverity = Codalus.LanguageServices.Protocol.DiagnosticSeverity;

namespace Codalus.LanguageServices.Host;

/// <summary>
/// Live diagnostics (ADR 0005). Open documents: compiler and analyzer diagnostics, recomputed shortly after each
/// edit. The whole solution: a low-priority background pass compiles every project (and with the
/// <c>solution</c> analysis scope also runs analyzers) and publishes diagnostics of closed files, so the Error List
/// shows build-breaking errors everywhere. Every pass is cancelled by newer changes.
/// </summary>
internal sealed class DiagnosticsService : IDisposable
{
    public const string ScopeOpenDocuments = "openDocuments";
    public const string ScopeSolution = "solution";
    public const string ScopeCurrentProject = "currentProject";

    private static readonly TimeSpan s_documentDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>A newly opened document waits longer: its first highlighting and folding go first.</summary>
    private static readonly TimeSpan s_openedDelay = TimeSpan.FromMilliseconds(1500);
    private static readonly TimeSpan s_backgroundDelay = TimeSpan.FromMilliseconds(1500);

    private readonly WorkspaceManager _workspace;
    private readonly AnalysisSolution _analysis;
    private readonly Func<PublishDiagnosticsParams, Task> _publish;
    private readonly Action<string> _log;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, CancellationTokenSource> _documentPasses = new(Paths.Comparer);
    private readonly Dictionary<string, Diagnostic[]> _background = new(Paths.Comparer);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(bool Project, bool Ide, bool Compiler), ConditionalWeakTable<Compilation, CompilationWithAnalyzers>> _analyzerTables = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly MemoryTrimmer _trimmer = new();
    private CancellationTokenSource? _backgroundPass;

    /// <summary>
    /// The reference assemblies the next session takes (M34c), emitted after the pass has published, one at a time: a
    /// project's latest only, carried over passes until written. <see cref="_entryWrites"/> counts each project's
    /// state writes, so an emit for a pass a newer one replaced doesn't mark the newer entry as having it.
    /// </summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<ProjectId, PendingReference> _pendingReferences = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<ProjectId, int> _entryWrites = new();
    private readonly SemaphoreSlim _referenceWriter = new(1, 1);
    private Task _referenceWrites = Task.CompletedTask;

    private sealed record PendingReference(ProjectId Project, string Folder, LanguageStateCache.Entry Entry, string? OwnKey, Compilation Compilation, int Write);

    public DiagnosticsService(WorkspaceManager workspace, AnalysisSolution analysis, Func<PublishDiagnosticsParams, Task> publish, Action<string> log)
    {
        _workspace = workspace;
        _analysis = analysis;
        _publish = publish;
        _log = log;
    }

    /// <summary>
    /// <see cref="ScopeOpenDocuments"/> (default), <see cref="ScopeCurrentProject"/> (the project at
    /// <see cref="AnalysisProject"/>) or <see cref="ScopeSolution"/>: where analyzers run.
    /// </summary>
    public string AnalysisScope { get; set; } = ScopeOpenDocuments;

    /// <summary>Whether suppressors run in the compilation that found the diagnostics (<see cref="Suppressors.Without"/>); tests turn it off for Roslyn's way.</summary>
    internal bool RunSuppressorsDirectly { get; set; } = true;

    private bool Direct => RunSuppressorsDirectly && Suppressors.CanRunDirectly;

    /// <summary>The project file whose analyzers run in every document with the <see cref="ScopeCurrentProject"/> scope.</summary>
    public string? AnalysisProject { get; set; }

    /// <summary>
    /// The scope one project is analyzed with: <see cref="ScopeSolution"/> for every project, or for the current one with
    /// <see cref="ScopeCurrentProject"/>; otherwise <see cref="ScopeOpenDocuments"/>. The background pass keeps a project's
    /// results by it, so switching the current project analyzes only the two projects involved again.
    /// </summary>
    internal static string ScopeOf(string scope, string? analysisProject, string? projectPath) =>
        scope == ScopeSolution || scope == ScopeCurrentProject && analysisProject is not null && projectPath is not null && Paths.Comparer.Equals(analysisProject, projectPath)
            ? ScopeSolution
            : ScopeOpenDocuments;

    /// <summary>
    /// Raised after a background pass over every project completes: (projects, documents, whether the solution had
    /// finished loading, so every project was in it).
    /// </summary>
    public event Action<int, int, bool>? BackgroundPassCompleted;

    // ------------------------------------------------------------------ open documents

    public void DocumentOpened(string path) => Schedule(path, s_openedDelay);

    public void DocumentChanged(string path) => Schedule(path, s_documentDelay);

    private void Schedule(string path, TimeSpan delay)
    {
        path = Path.GetFullPath(path);
        CancellationToken token;
        CancellationTokenSource? previous;
        lock (_gate)
        {
            _documentPasses.Remove(path, out previous);
            var cts = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _documentPasses[path] = cts;
            token = cts.Token;
        }

        Cancel(previous);

        _ = Task.Run(async () =>
        {
            Interlocked.Increment(ref _documentPassesRunning);
            try
            {
                await Task.Delay(delay, token).ConfigureAwait(false);
                await AnalyzeOpenDocumentAsync(path, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _log($"Diagnostics failed for {Path.GetFileName(path)}: {ex.Message}");
            }
            finally
            {
                Interlocked.Decrement(ref _documentPassesRunning);
            }
        }, CancellationToken.None);
        ScheduleBackground();
    }

    /// <summary>A closed document shows what the background pass found for it (or nothing).</summary>
    public void DocumentClosed(string path)
    {
        path = Path.GetFullPath(path);
        CancellationTokenSource? previous;
        lock (_gate)
        {
            _documentPasses.Remove(path, out previous);
        }

        Cancel(previous);
        Diagnostic[] background;
        lock (_gate)
        {
            background = _background.GetValueOrDefault(path) ?? [];
        }

        _ = _publish(new PublishDiagnosticsParams(DocumentUris.FromPath(path), null, background));
    }

    private async Task AnalyzeOpenDocumentAsync(string path, CancellationToken cancellationToken)
    {
        // The analysis solution while the projects its project references haven't compiled (M34c).
        var version = _workspace.Version(path);
        var solution = await _analysis.ForDocumentAsync(path, cancellationToken).ConfigureAwait(false);
        if (_workspace.Version(path) != version)
        {
            return; // edited meanwhile: that edit scheduled its own pass
        }
        if (Razor.RazorFiles.IsRazor(path))
        {
            await AnalyzeRazorAsync(solution, path, version, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (await WorkspaceManager.FindDocumentAsync(solution, DocumentUris.FromPath(path), cancellationToken).ConfigureAwait(false) is not { } document)
        {
            return;
        }

        var tree = await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false);
        if (tree is not null && IsProvisional(document.Project))
        {
            // Its project hasn't loaded yet (Miscellaneous Files) or misses projects it references: only syntax is sure.
            await _publish(new PublishDiagnosticsParams(DocumentUris.FromPath(path), version, Convert(tree.GetDiagnostics(cancellationToken), tree))).ConfigureAwait(false);
            return;
        }

        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (tree is null || model is null)
        {
            return;
        }

        var diagnostics = await DiagnosticsInSpanAsync(document, null, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        await _publish(new PublishDiagnosticsParams(DocumentUris.FromPath(path), version, Convert(diagnostics, tree))).ConfigureAwait(false);
        _trimmer.WorkDone();
    }

    /// <summary>A Razor file's diagnostics (ADR 0023): its generated documents', where they map into the file.</summary>
    private async Task AnalyzeRazorAsync(Solution solution, string path, int? version, CancellationToken cancellationToken)
    {
        if (await Razor.RazorMapping.CreateAsync(solution, path, cancellationToken).ConfigureAwait(false) is not { } mapping)
        {
            return;
        }

        if (IsProvisional(mapping.Generated.Project))
        {
            await _publish(new PublishDiagnosticsParams(DocumentUris.FromPath(path), version, [])).ConfigureAwait(false);
            return;
        }

        var diagnostics = new List<RoslynDiagnostic>();
        foreach (var part in mapping.Parts)
        {
            diagnostics.AddRange(await DiagnosticsInSpanAsync(part.Document, null, cancellationToken).ConfigureAwait(false));
        }

        cancellationToken.ThrowIfCancellationRequested();
        await _publish(new PublishDiagnosticsParams(DocumentUris.FromPath(path), version, ConvertRazor(diagnostics, path))).ConfigureAwait(false);
        _trimmer.WorkDone();
    }

    /// <summary>The diagnostics that map into the Razor file <paramref name="path"/>, with their Razor ranges.</summary>
    private static Diagnostic[] ConvertRazor(IEnumerable<RoslynDiagnostic> diagnostics, string path) =>
        [.. diagnostics
            .Where(d => !d.IsSuppressed && d.Location.IsInSource && d.Severity != RoslynSeverity.Hidden)
            .Select(d => (Diagnostic: d, Mapped: d.Location.GetMappedLineSpan()))
            .Where(d => d.Mapped.HasMappedPath && Paths.Comparer.Equals(Path.GetFullPath(d.Mapped.Path), Path.GetFullPath(path)))
            .DistinctBy(d => (d.Diagnostic.Id, d.Mapped.Span, d.Diagnostic.GetMessage(System.Globalization.CultureInfo.CurrentCulture)))
            .Select(d => Convert(d.Diagnostic) with { Range = Positions.ToRange(d.Mapped.Span) })];

    /// <summary>
    /// Compiler, project analyzer and (for documents up to <see cref="IdeAnalyzerLineLimit"/> lines) IDE analyzer
    /// diagnostics of a document, optionally only those in <paramref name="span"/> (code fixes).
    /// </summary>
    public async Task<IReadOnlyList<RoslynDiagnostic>> DiagnosticsInSpanAsync(Document document, Microsoft.CodeAnalysis.Text.TextSpan? span, CancellationToken cancellationToken)
    {
        var tree = await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false);
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        if (tree is null || model is null)
        {
            return [];
        }

        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var withIde = text.Lines.Count <= IdeAnalyzerLineLimit;
        var isMisc = document.Project.Id == _workspace.MiscellaneousProjectId;
        var analyzers = Analyzers(document.Project, model.Compilation, includeProject: !isMisc, includeIde: withIde, compilerDiagnostics: !Direct);

        // Without the compiler warnings the project's suppressors hide, as the build (#659).
        var diagnostics = model.GetDiagnostics(span, cancellationToken).ToList();
        if (!isMisc)
        {
            diagnostics = await Suppressors.WithoutSuppressedAsync(diagnostics, Suppressors.Of(document.Project), () => analyzers, model, document.Project.AnalyzerOptions, span, Direct,
                _log, cancellationToken).ConfigureAwait(false);
        }

        if (analyzers is not null)
        {
            // The compiler's analyzer is among them for the suppressors alone: the rest run without it.
            var compiler = Suppressors.CompilerAnalyzer(document.Project.Language);
            var others = compiler is not null && analyzers.Analyzers.Contains(compiler) ? analyzers.Analyzers.Remove(compiler) : analyzers.Analyzers;
            diagnostics.AddRange((await analyzers.GetAnalyzerSyntaxDiagnosticsAsync(tree, others, cancellationToken).ConfigureAwait(false))
                .Where(d => InSpan(d, span)));

            // A span does not limit what symbol-end actions report: Roslyn's "Make member readonly" (IDE0251) reports
            // every member of the struct from the struct's end, so the caret's line got its siblings' fixes too (#571).
            diagnostics.AddRange((await analyzers.GetAnalyzerSemanticDiagnosticsAsync(model, span, others, cancellationToken).ConfigureAwait(false))
                .Where(d => InSpan(d, span)));
        }

        return [.. diagnostics.Where(d => !BuildDivergence.IsCompilationReferenceArtifact(d, model.Compilation, cancellationToken))];
    }

    private static bool InSpan(RoslynDiagnostic diagnostic, Microsoft.CodeAnalysis.Text.TextSpan? span) =>
        span is not { } filter || (diagnostic.Location.IsInSource && diagnostic.Location.SourceSpan.IntersectsWith(filter));

    /// <summary>Roslyn's IDE analyzers are skipped for very large files, which they would slow down a lot.</summary>
    public const int IdeAnalyzerLineLimit = 10_000;

    // ------------------------------------------------------------------ the whole solution

    /// <summary>
    /// Restarts the background pass after a quiet period: <paramref name="delay"/>, or 1.5 s, which lets a burst of edits
    /// settle (projects that finished loading need no such wait, M34c).
    /// </summary>
    public void ScheduleBackground(TimeSpan? delay = null) => ScheduleBackground(delay, full: false);

    /// <summary>
    /// The background pass after <paramref name="delay"/>; a <paramref name="full"/> one analyzes whole every project a
    /// partial pass analyzed in part (an edit's own pass, scheduled again meanwhile, replaces it, and schedules it again).
    /// </summary>
    private void ScheduleBackground(TimeSpan? delay, bool full)
    {
        CancellationToken token;
        CancellationTokenSource? previous;
        lock (_gate)
        {
            previous = _backgroundPass;
            _backgroundPass = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            token = _backgroundPass.Token;
        }

        Cancel(previous);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(delay ?? s_backgroundDelay, token).ConfigureAwait(false);
                await BackgroundPassAsync(full, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _log($"Solution diagnostics failed: {ex}"); // with the stack: a failure here is a bug to find
            }
        }, CancellationToken.None);
    }

    /// <summary>
    /// <paramref name="included"/> in dependency order (referenced projects first), the open documents' projects and
    /// everything they reference before the rest.
    /// </summary>
    private List<Project> Ordered(Solution solution, HashSet<ProjectId> included)
    {
        var graph = solution.GetProjectDependencyGraph();
        var urgent = new HashSet<ProjectId>();
        foreach (var id in _workspace.OpenPaths.SelectMany(p => solution.GetDocumentIdsWithFilePath(p)).Select(d => d.ProjectId).Distinct())
        {
            urgent.Add(id);
            urgent.UnionWith(graph.GetProjectsThatThisProjectTransitivelyDependsOn(id));
        }

        var sorted = graph.GetTopologicallySortedProjects().Where(included.Contains).ToList();
        return [.. sorted.Where(urgent.Contains).Concat(sorted.Where(id => !urgent.Contains(id))).Select(solution.GetProject).OfType<Project>()];
    }

    /// <summary>Whether a project's semantic diagnostics would be false alarms while the solution loads (M34b).</summary>
    private bool IsProvisional(Project project) =>
        _workspace.Loading && (project.Id == _workspace.MiscellaneousProjectId || _workspace.IsIncomplete(project.Id));

    /// <summary>
    /// What a background pass found in one project, kept while the project and everything it references are unchanged
    /// (its dependent version, references and the analysis scope), so the next pass skips it.
    /// </summary>
    private sealed record ProjectPass(
        PassVersion Version,
        IReadOnlyList<MetadataReference> References,
        IReadOnlyList<AnalyzerReference> Analyzers,
        string Scope,
        int Documents,
        IReadOnlyList<(string Path, Diagnostic[] Items)> Found)
    {
        /// <summary>What the project's source generators wrote, when it compiled in the pass and others reference it.</summary>
        public string? Generated { get; init; }

        /// <summary>Its documents' text versions and its semantic version when it was analyzed (for a partial pass).</summary>
        public IReadOnlyDictionary<DocumentId, VersionStamp>? Texts { get; init; }

        public VersionStamp? Semantic { get; init; }

        /// <summary>Only its changed documents were analyzed: a full pass, after a pause, checks it whole.</summary>
        public bool Partial { get; init; }
    }

    /// <summary>
    /// The compiler's diagnostics that only a whole compilation reports (fields and events never used or assigned): a
    /// partial pass keeps a changed file's from the last full one.
    /// </summary>
    private static readonly HashSet<string> s_compilationLevel = new(["CS0067", "CS0169", "CS0414", "CS0649"], StringComparer.Ordinal);

    /// <summary>At most this many changed documents of a project are analyzed alone; more, and the project is analyzed whole.</summary>
    private const int PartialDocuments = 8;

    /// <summary>How long after a partial pass, with no edit, the full pass checks the projects it analyzed in part.</summary>
    private static readonly TimeSpan s_fullPassDelay = TimeSpan.FromSeconds(10);

    private static Dictionary<DocumentId, VersionStamp> TextVersions(Project project)
    {
        var versions = new Dictionary<DocumentId, VersionStamp>();
        foreach (var document in project.Documents)
        {
            if (document.TryGetTextVersion(out var version))
            {
                versions[document.Id] = version;
            }
        }

        return versions;
    }

    /// <summary>The documents whose text changed since <paramref name="texts"/>, or null when documents came or went.</summary>
    private static List<Document>? ChangedDocuments(Project project, IReadOnlyDictionary<DocumentId, VersionStamp> texts)
    {
        if (project.DocumentIds.Count != texts.Count)
        {
            return null;
        }

        var changed = new List<Document>();
        foreach (var document in project.Documents)
        {
            if (!texts.TryGetValue(document.Id, out var before))
            {
                return null;
            }

            if (!document.TryGetTextVersion(out var now) || now != before)
            {
                changed.Add(document);
            }
        }

        return changed;
    }

    /// <summary>
    /// When a project's diagnostics are the same as in the last pass: its dependent version (anything below it changed,
    /// method bodies included), or else its own version with the semantic versions of the projects it references. A
    /// method body edited in a project changes neither for the projects above it: Roslyn's semantic version moves
    /// only with what isn't in a member's body (declarations, constants, attributes), and its project's options.
    /// </summary>
    private sealed record PassVersion(VersionStamp Dependent, string Own);

    private static async Task<PassVersion> VersionOfAsync(Project project, CancellationToken cancellationToken)
    {
        var own = new System.Text.StringBuilder()
            .Append(project.Version).Append('|')
            .Append(await project.GetLatestDocumentVersionAsync(cancellationToken).ConfigureAwait(false));
        foreach (var config in project.AnalyzerConfigDocuments)
        {
            own.Append("|c").Append(await config.GetTextVersionAsync(cancellationToken).ConfigureAwait(false));
        }

        foreach (var reference in project.ProjectReferences.OrderBy(r => r.ProjectId.Id))
        {
            own.Append("|r").Append(reference.ProjectId.Id).Append(string.Join(',', reference.Aliases)).Append(reference.EmbedInteropTypes);
            if (project.Solution.GetProject(reference.ProjectId) is { } below)
            {
                own.Append('=').Append(await below.GetDependentSemanticVersionAsync(cancellationToken).ConfigureAwait(false));
            }
        }

        return new PassVersion(await project.GetDependentVersionAsync(cancellationToken).ConfigureAwait(false), own.ToString());
    }

    /// <summary>A digest of the documents a project's generators wrote (null without any).</summary>
    private static async Task<string?> GeneratedOfAsync(Project project, CancellationToken cancellationToken)
    {
        var documents = await project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false);
        var hash = new System.HashCode();
        var any = false;
        foreach (var document in documents.OrderBy(d => d.HintName, StringComparer.Ordinal))
        {
            any = true;
            hash.Add(document.HintName, StringComparer.Ordinal);
            var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
            foreach (var b in text.GetChecksum())
            {
                hash.Add(b);
            }
        }

        return any ? $"{documents.Count()}:{hash.ToHashCode()}" : null;
    }

    private Dictionary<ProjectId, ProjectPass> _passes = [];

    /// <summary>
    /// The background pass, once the solution has loaded (M34b): every project's diagnostics, published for closed files.
    /// A project unchanged since the last pass keeps its diagnostics; so does one whose key matches what the last session
    /// stored (M34c, <see cref="LanguageStateCache"/>), without being compiled. The rest compile in parallel, dependencies
    /// first and the open documents' projects before the others, in the <see cref="AnalysisSolution"/> (against reference
    /// assemblies of unchanged projects) when the projects they reference haven't compiled. Then the projects the open
    /// documents reference compile in the workspace (<see cref="WarmUp"/>), for navigation.
    /// </summary>
    private async Task BackgroundPassAsync(bool full, CancellationToken cancellationToken)
    {
        // A pass cancelled by an edit keeps what it had finished: each project's entry stands for its version only, so
        // the next pass takes those whose versions didn't change instead of compiling them again.
        var progress = new PassProgress(Interlocked.Increment(ref _passSequence)) { Full = full };
        try
        {
            await RunPassAsync(progress, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            KeepFinished(progress);
            throw;
        }
    }

    /// <summary>A running pass's results so far, and the projects of them that are provisional (#208).</summary>
    private sealed class PassProgress(long sequence)
    {
        public long Sequence { get; } = sequence;

        public System.Collections.Concurrent.ConcurrentDictionary<ProjectId, ProjectPass>? Results { get; set; }

        public HashSet<ProjectId>? Provisional { get; set; }

        /// <summary>Every project analyzed whole: none in part, and none of a partial pass's kept.</summary>
        public bool Full { get; init; }
    }

    private long _passSequence;

    /// <summary>The pass whose results <see cref="_passes"/> holds (a cancelled pass's never replace a newer one's).</summary>
    private long _passesFrom;

    private void KeepFinished(PassProgress progress)
    {
        if (progress.Results is not { IsEmpty: false } results)
        {
            return;
        }

        var provisional = progress.Provisional ?? [];
        lock (_gate)
        {
            if (_passesFrom > progress.Sequence)
            {
                return;
            }

            var merged = new Dictionary<ProjectId, ProjectPass>(_passes);
            foreach (var (id, pass) in results)
            {
                if (!provisional.Contains(id))
                {
                    merged[id] = pass;
                }
            }

            _passes = merged;
            _passesFrom = progress.Sequence;
        }
    }

    private async Task RunPassAsync(PassProgress progress, CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var reused = 0;
        var persisted = 0;
        var solution = _workspace.CurrentSolution;
        var generation = _workspace.Generation;
        var loading = _workspace.Loading;
        if (loading)
        {
            // The whole solution waits until it has loaded (M34b): passes over the projects loaded so far would be
            // cancelled by the next update, and they take the processors the design-time builds and open documents need.
            BackgroundPassCompleted?.Invoke(_workspace.ProjectCount, 0, false);
            return;
        }

        var (requested, current) = (AnalysisScope, AnalysisProject);
        string ScopeFor(Project project) => ScopeOf(requested, current, project.FilePath);
        var included = solution.Projects
            .Where(p => p.Id != _workspace.MiscellaneousProjectId)
            .Select(p => p.Id)
            .ToHashSet();
        var projects = Ordered(solution, included);
        Dictionary<ProjectId, ProjectPass> previous;
        bool usePersisted;
        lock (_gate)
        {
            previous = _passes;
            usePersisted = LanguageStateCache.Enabled && _persistedGeneration != generation;
        }

        // Keys only on the first pass of a set of projects, and on the pass that checks again what compiled against
        // reference assemblies reused across a change (#208): later passes follow edits, and the next session finds a
        // project edited since then changed anyway. Reuse across a change only on the first pass.
        bool correcting;
        lock (_gate)
        {
            correcting = _checkAgain.Count > 0;
            _checkAgain.Clear();
        }

        _analysis.ReuseAcrossChanges = usePersisted;
        var keys = usePersisted || correcting ? _workspace.Keys() : null;
        var hasDependents = solution.Projects.SelectMany(p => p.ProjectReferences).Select(r => r.ProjectId).ToHashSet();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2), CancellationToken = cancellationToken };
        var results = progress.Results = new System.Collections.Concurrent.ConcurrentDictionary<ProjectId, ProjectPass>();
        var versions = new System.Collections.Concurrent.ConcurrentDictionary<ProjectId, PassVersion>();

        // Kept because only method bodies changed below them: checked again if a generator below wrote something else.
        var bodiesBelow = new System.Collections.Concurrent.ConcurrentDictionary<ProjectId, byte>();
        await Parallel.ForEachAsync(projects, parallel, async (project, token) =>
        {
            var version = versions[project.Id] = await VersionOfAsync(project, token).ConfigureAwait(false);
            var scope = ScopeFor(project);
            if (previous.TryGetValue(project.Id, out var cached) && !(progress.Full && cached.Partial) && (cached.Version.Dependent == version.Dependent || cached.Version.Own == version.Own) && cached.Scope == scope
                && cached.References.SequenceEqual(project.MetadataReferences) && cached.Analyzers.SequenceEqual(project.AnalyzerReferences))
            {
                // Unchanged since the last pass, with everything it references, or what changed below were bodies.
                if (cached.Version.Dependent != version.Dependent)
                {
                    bodiesBelow[project.Id] = 0;
                }

                results[project.Id] = cached with { Version = version };
                Interlocked.Increment(ref reused);
                return;
            }

            if (usePersisted && keys?.Key(project.Id) is { } key && LanguageStateCache.Folder(keys.Project(project.Id)?.Parsed) is { } folder
                && LanguageStateCache.Read(folder) is { } entry && entry.Key == key && entry.Scope == scope)
            {
                // Unchanged since the last session (M34c): its diagnostics without compiling it.
                results[project.Id] = new ProjectPass(version, [.. project.MetadataReferences], [.. project.AnalyzerReferences], scope, entry.Documents,
                    [.. entry.Files.Where(f => File.Exists(f.Path)).Select(f => (f.Path, f.Items))]);
                Interlocked.Increment(ref persisted);
            }
        }).ConfigureAwait(false);

        // The rest compile: in the analysis solution when what they reference hasn't compiled in the workspace.
        var compile = projects.Where(p => !results.ContainsKey(p.Id)).Select(p => p.Id).ToList();
        var analysis = solution;
        if (compile.Any(id => !AnalysisSolution.IsLive(solution, id)) && await _analysis.GetAsync(cancellationToken).ConfigureAwait(false) is { } forked)
        {
            analysis = forked;
        }

        var timings = new System.Collections.Concurrent.ConcurrentBag<(string Project, double Milliseconds)>();
        var toCompile = compile.Select(analysis.GetProject).OfType<Project>().ToList();

        // What compiles against a reference assembly reused across a change below it (#208), directly or through a
        // project that does, may be wrong where that change altered its public surface: shown now, kept for nothing,
        // and checked again from source by the next pass.
        var reusedImages = ReferenceEquals(analysis, solution) ? [] : _analysis.Images.Where(i => i.Value.Origin == AnalysisSolution.ReusedOrigin).Select(i => i.Key).ToHashSet();
        var provisional = progress.Provisional = new HashSet<ProjectId>();
        if (reusedImages.Count > 0)
        {
            var graph = solution.GetProjectDependencyGraph();
            provisional.UnionWith(toCompile.Select(p => p.Id).Where(id => graph.GetProjectsThatThisProjectTransitivelyDependsOn(id).Overlaps(reusedImages)));
        }
        await Parallel.ForEachAsync(toCompile, parallel, async (project, token) =>
        {
            var compiling = System.Diagnostics.Stopwatch.GetTimestamp();
            await project.GetCompilationAsync(token).ConfigureAwait(false);
            timings.Add((project.Name, System.Diagnostics.Stopwatch.GetElapsedTime(compiling).TotalMilliseconds));
        }).ConfigureAwait(false);

        async ValueTask AnalyzeAsync(Project project, CancellationToken token)
        {
            var version = versions[project.Id];
            if (await project.GetCompilationAsync(token).ConfigureAwait(false) is not { } compilation)
            {
                return;
            }

            var scope = ScopeFor(project);
            var semantic = await project.GetSemanticVersionAsync(token).ConfigureAwait(false);

            // Only method bodies of a few of its files changed (its semantic version stands): those files are analyzed
            // alone, the rest keep the last pass's diagnostics, and a full pass after a pause checks the project whole.
            if (!progress.Full && !provisional.Contains(project.Id) && previous.TryGetValue(project.Id, out var before)
                && before is { Texts: { } texts, Semantic: { } kept } && kept == semantic && before.Scope == scope
                && before.References.SequenceEqual(project.MetadataReferences) && before.Analyzers.SequenceEqual(project.AnalyzerReferences)
                && ChangedDocuments(project, texts) is { Count: > 0 and <= PartialDocuments } changed)
            {
                var partial = before.Found.Where(f => !changed.Any(d => Paths.Comparer.Equals(d.FilePath, f.Path))).ToList();
                var suppressors = Suppressors.Of(project);
                CompilationWithAnalyzers? suppressing = null;
                foreach (var document in changed)
                {
                    if (document.FilePath is not { Length: > 0 } path || await document.GetSyntaxTreeAsync(token).ConfigureAwait(false) is not { } tree
                        || await document.GetSemanticModelAsync(token).ConfigureAwait(false) is not { } model)
                    {
                        continue;
                    }

                    var items = model.GetDiagnostics(null, token).Where(d => !BuildDivergence.IsCompilationReferenceArtifact(d, model.Compilation, token)).ToList();
                    // Without the compiler warnings the project's suppressors hide (#659); Roslyn's way, with the compiler's
                    // analyzer in a compilation made for the first file that has one they may hide.
                    items = await Suppressors.WithoutSuppressedAsync(items, suppressors, () => suppressing ??= SuppressingAnalyzers(project, compilation, suppressors),
                        model, project.AnalyzerOptions, null, Direct, _log, token).ConfigureAwait(false);

                    if (scope == ScopeSolution && Analyzers(project, compilation, includeProject: true, includeIde: false) is { } fileAnalyzers)
                    {
                        items.AddRange(await fileAnalyzers.GetAnalyzerSyntaxDiagnosticsAsync(tree, token).ConfigureAwait(false));
                        items.AddRange(await fileAnalyzers.GetAnalyzerSemanticDiagnosticsAsync(model, null, token).ConfigureAwait(false));
                    }

                    var converted = Convert(items, tree);
                    var carried = before.Found.Where(f => Paths.Comparer.Equals(f.Path, path)).SelectMany(f => f.Items).Where(d => d.Code is { } code && s_compilationLevel.Contains(code));
                    Diagnostic[] all = [.. converted, .. carried.Where(c => !converted.Contains(c, DiagnosticComparer.Instance))];
                    if (all.Length > 0)
                    {
                        partial.Add((path, all));
                    }
                }

                // Not written for the next session, nor its reference assembly: the full pass does.
                results[project.Id] = new ProjectPass(version, [.. project.MetadataReferences], [.. project.AnalyzerReferences], scope, project.DocumentIds.Count, partial)
                {
                    Generated = before.Generated,
                    Texts = TextVersions(project),
                    Semantic = semantic,
                    Partial = true,
                };
                return;
            }

            List<RoslynDiagnostic> diagnostics;
            var projectSuppressors = scope == ScopeSolution ? [] : Suppressors.Of(project);
            if (scope == ScopeSolution && Analyzers(project, compilation, includeProject: true, includeIde: false) is { } analyzers)
            {
                // One bind for the compiler's and the analyzers' diagnostics (their compilation binds the project again
                // otherwise), with the project's suppressors applied to both, as the build does.
                var all = await analyzers.GetAllDiagnosticsAsync(token).ConfigureAwait(false);
                diagnostics = [.. all.Where(d => !BuildDivergence.IsCompilationReferenceArtifact(d, analyzers.Compilation, token))];
            }
            else if (!projectSuppressors.IsEmpty && Direct
                     && Suppressors.Without(compilation.GetDiagnostics(token), projectSuppressors, compilation, project.AnalyzerOptions, SemanticModels(compilation), _log, token) is { } unsuppressed)
            {
                // The project's suppressors over the compiler's diagnostics, as the build runs them (#659): EF Core's hides
                // CS8618 on DbSet properties. In the compilation that found them, where only the warnings they name cost.
                diagnostics = [.. unsuppressed.Where(d => !BuildDivergence.IsCompilationReferenceArtifact(d, compilation, token))];
            }
            else if (!projectSuppressors.IsEmpty)
            {
                // Roslyn's way, where this Roslyn can't run them so: the project's suppressors alone over the compiler's
                // diagnostics. One bind, as above, in a compilation of theirs that the pass drops.
                var suppressing = compilation.WithAnalyzers([.. projectSuppressors], AnalyzerOptions(project));
                var all = await suppressing.GetAllDiagnosticsAsync(token).ConfigureAwait(false);
                diagnostics = [.. all.Where(d => !BuildDivergence.IsCompilationReferenceArtifact(d, suppressing.Compilation, token))];
            }
            else
            {
                diagnostics = [.. compilation.GetDiagnostics(token).Where(d => !BuildDivergence.IsCompilationReferenceArtifact(d, compilation, token))];
            }

            var found = new List<(string, Diagnostic[])>();
            foreach (var group in diagnostics.Where(d => d.Location.IsInSource).GroupBy(d => d.Location.SourceTree!))
            {
                if (group.Key.FilePath is { Length: > 0 } path && File.Exists(path))
                {
                    found.Add((path, Convert(group, group.Key)));
                }
                else if (Razor.RazorLocations.IsRazorGenerated(group.Key.FilePath) && Razor.RazorLocations.SourceFile(group.Key) is { } razor && File.Exists(razor))
                {
                    found.Add((razor, ConvertRazor(group, razor)));
                }
                else if (Razor.RazorLocations.IsRazorGenerated(group.Key.FilePath))
                {
                    // A declaration document (the .NET 11 SDK's generator, M30b) has no checksum: its diagnostics go to
                    // the component they map into (not the _Imports file every document maps).
                    foreach (var file in group.Select(d => d.Location.GetMappedLineSpan()).Where(m => m.HasMappedPath && Razor.RazorFiles.IsRazor(m.Path) && !Razor.RazorLocations.IsImports(m.Path))
                                 .Select(m => Path.GetFullPath(m.Path)).Distinct(Paths.Comparer).Where(File.Exists))
                    {
                        found.Add((file, ConvertRazor(group, file)));
                    }
                }
            }

            results[project.Id] = new ProjectPass(version, [.. project.MetadataReferences], [.. project.AnalyzerReferences], scope, project.DocumentIds.Count, found)
            {
                Generated = hasDependents.Contains(project.Id) ? await GeneratedOfAsync(project, token).ConfigureAwait(false) : null,
                Texts = TextVersions(project),
                Semantic = semantic,
            };
            if (!provisional.Contains(project.Id) && keys?.Key(project.Id) is { } key && LanguageStateCache.Folder(keys.Project(project.Id)?.Parsed) is { } folder)
            {
                // For the next session (M34c): the diagnostics now and, for a project others reference, its reference
                // assembly once the pass has published (its emit isn't on the way to the diagnostics).
                var entry = new LanguageStateCache.Entry(LanguageStateCache.Schema, key, scope, project.DocumentIds.Count,
                    [.. found.Select(f => new LanguageStateCache.FileDiagnostics(f.Item1, f.Item2))]);
                await _referenceWriter.WaitAsync(token).ConfigureAwait(false);
                int write;
                try
                {
                    write = _entryWrites.AddOrUpdate(project.Id, 1, (_, n) => n + 1);
                    LanguageStateCache.Write(folder, entry);
                }
                finally
                {
                    _referenceWriter.Release();
                }

                if (hasDependents.Contains(project.Id))
                {
                    _pendingReferences[project.Id] = new PendingReference(project.Id, folder, entry, keys.OwnKey(project.Id), compilation, write);
                }
            }
        }

        await Parallel.ForEachAsync(toCompile, parallel, AnalyzeAsync).ConfigureAwait(false);

        // A project kept because only bodies changed below it compiles after all where a generator below wrote
        // something else: generated code (from a body, say) can change what the project sees.
        if (!bodiesBelow.IsEmpty)
        {
            _log($"Solution diagnostics: {bodiesBelow.Count} project(s) kept, only method bodies changed below them.");
            var generatorChanged = toCompile.Select(p => p.Id)
                .Where(id => !(previous.TryGetValue(id, out var before) && results.TryGetValue(id, out var now) && before.Generated == now.Generated))
                .ToHashSet();
            if (generatorChanged.Count > 0)
            {
                var graph = solution.GetProjectDependencyGraph();
                var again = bodiesBelow.Keys.Where(id => graph.GetProjectsThatThisProjectTransitivelyDependsOn(id).Overlaps(generatorChanged))
                    .Select(analysis.GetProject).OfType<Project>().ToList();
                if (again.Count > 0)
                {
                    reused -= again.Count;
                    if (reusedImages.Count > 0)
                    {
                        provisional.UnionWith(again.Select(p => p.Id).Where(id => graph.GetProjectsThatThisProjectTransitivelyDependsOn(id).Overlaps(reusedImages)));
                    }

                    _log($"Solution diagnostics: {again.Count} of them compiled after all: a generator below them wrote something else.");
                    toCompile.AddRange(again);
                    await Parallel.ForEachAsync(again, parallel, async (project, token) =>
                    {
                        await project.GetCompilationAsync(token).ConfigureAwait(false);
                        await AnalyzeAsync(project, token).ConfigureAwait(false);
                    }).ConfigureAwait(false);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var foundFiles = new Dictionary<string, Diagnostic[]>(Paths.Comparer);
        foreach (var (path, items) in results.Values.SelectMany(r => r.Found))
        {
            foundFiles[path] = [.. (foundFiles.GetValueOrDefault(path) ?? []).Concat(items)];
        }

        var documents = results.Values.Sum(r => r.Documents);
        var compiled = results.Count;
        if (System.Diagnostics.Stopwatch.GetElapsedTime(started) is { TotalSeconds: > 5 } || usePersisted || correcting)
        {
            _log($"Solution diagnostics: {compiled} project(s) in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms ({reused} unchanged since the last pass, "
                 + $"{persisted} since the last session, {toCompile.Count} compiled{(ReferenceEquals(analysis, solution) ? string.Empty : $", {_analysis.Images.Count} as reference assemblies")})."
                 + (timings.IsEmpty ? string.Empty : " Slowest: " + string.Join(", ", timings.OrderByDescending(t => t.Milliseconds).Take(5).Select(t => $"{t.Project} {t.Milliseconds:0} ms")) + "."));
        }

        lock (_gate)
        {
            _passes = new Dictionary<ProjectId, ProjectPass>(results.Where(r => !provisional.Contains(r.Key)));
            _passesFrom = progress.Sequence;
            _checkAgain.UnionWith(provisional);
            if (usePersisted)
            {
                _persistedGeneration = generation;
            }
        }

        if (provisional.Count > 0)
        {
            _log($"{provisional.Count} project(s) compiled against reference assemblies reused across a change below them: checked again from source.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        List<string> changed;
        lock (_gate)
        {
            // Only files whose diagnostics changed: unchanged projects keep the same diagnostics (the same instances).
            changed = [.. _background.Keys.Union(foundFiles.Keys, Paths.Comparer)
                .Where(p => !(_background.TryGetValue(p, out var before) && foundFiles.TryGetValue(p, out var after) && before.SequenceEqual(after, DiagnosticComparer.Instance)))];
            _background.Clear();
            foreach (var (path, diagnostics) in foundFiles)
            {
                _background[path] = diagnostics;
            }
        }

        foreach (var path in changed.Where(p => !_workspace.IsOpen(p)))
        {
            await _publish(new PublishDiagnosticsParams(DocumentUris.FromPath(path), null, foundFiles.GetValueOrDefault(path) ?? [])).ConfigureAwait(false);
        }

        BackgroundPassCompleted?.Invoke(compiled, documents, true);
        _trimmer.WorkDone();
        WriteReferences();
        if (GeneratorTimings.Enabled)
        {
            await GeneratorTimings.LogAsync(toCompile, _log, cancellationToken).ConfigureAwait(false);
        }

        WarmUp(generation);
        if (provisional.Count > 0)
        {
            ScheduleBackground(TimeSpan.Zero);
        }
        else if (results.Values.Count(r => r.Partial) is var parts and > 0)
        {
            _log($"Solution diagnostics: {parts} project(s) analyzed in part (their changed files only), checked whole after a pause.");
            ScheduleBackground(s_fullPassDelay, full: true);
        }
    }

    private int _persistedGeneration = -1;

    /// <summary>Emits the pending reference assemblies, after what is emitting now.</summary>
    private void WriteReferences()
    {
        if (_pendingReferences.IsEmpty)
        {
            return;
        }

        var token = _lifetime.Token;
        lock (_gate)
        {
            _referenceWrites = _referenceWrites.ContinueWith(_ => WriteReferencesAsync(token), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
        }
    }

    private async Task WriteReferencesAsync(CancellationToken cancellationToken)
    {
        var written = 0;
        foreach (var id in _pendingReferences.Keys.ToList())
        {
            if (cancellationToken.IsCancellationRequested || !_pendingReferences.TryRemove(id, out var pending))
            {
                break;
            }

            try
            {
                await _referenceWriter.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                // A newer pass wrote this project's state since: its own pending emit stands for it.
                if (_entryWrites.GetValueOrDefault(pending.Project) != pending.Write)
                {
                    continue;
                }

                if (await Task.Run(() => LanguageStateCache.WriteReference(pending.Folder, pending.Compilation, cancellationToken), CancellationToken.None).ConfigureAwait(false))
                {
                    LanguageStateCache.Write(pending.Folder, pending.Entry with { ReferenceKey = pending.Entry.Key, OwnKey = pending.OwnKey });
                    written++;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            finally
            {
                _referenceWriter.Release();
            }
        }

        if (written > 0)
        {
            _log($"Reference assemblies for the next session: {written} written.");
            _trimmer.WorkDone();
        }
    }

    /// <summary>Waits, up to <paramref name="limit"/>, for the pending reference assemblies to be written (the host's shutdown).</summary>
    public Task FlushReferencesAsync(TimeSpan limit)
    {
        Task writes;
        lock (_gate)
        {
            writes = _referenceWrites;
        }

        return writes.WaitAsync(limit).ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>The projects the next pass checks again from source (#208), and writes for the next session.</summary>
    private readonly HashSet<ProjectId> _checkAgain = [];
    private int _documentPassesRunning;
    private int _warmUpGeneration = -1;

    /// <summary>
    /// Compiles, in the workspace, the projects the open documents' projects reference (M34c), so navigation and the
    /// open documents themselves move from the analysis solution to the workspace's sources. Edits don't cancel it: the
    /// projects it compiles don't change with them. A change of projects does.
    /// </summary>
    private void WarmUp(int generation)
    {
        lock (_gate)
        {
            if (_warmUpGeneration == generation)
            {
                return;
            }

            _warmUpGeneration = generation;
        }

        var token = _lifetime.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                // After the open documents' own diagnostics: they need the processors first.
                while (Volatile.Read(ref _documentPassesRunning) > 0 && _workspace.Generation == generation)
                {
                    await Task.Delay(250, token).ConfigureAwait(false);
                }

                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var solution = _workspace.CurrentSolution;
                var graph = solution.GetProjectDependencyGraph();
                var open = _workspace.OpenPaths.SelectMany(p => solution.GetDocumentIdsWithFilePath(p)).Select(d => d.ProjectId)
                    .Where(id => id != _workspace.MiscellaneousProjectId).ToHashSet();
                var needed = open.SelectMany(graph.GetProjectsThatThisProjectTransitivelyDependsOn).ToHashSet();
                var ordered = graph.GetTopologicallySortedProjects().Where(needed.Contains).Select(solution.GetProject).OfType<Project>().Where(p => !p.TryGetCompilation(out _)).ToList();
                if (ordered.Count == 0)
                {
                    _analysis.Release();
                    return;
                }

                // Low priority: a quarter of the processors, behind the open documents' own work.
                var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 4), CancellationToken = token };
                await Parallel.ForEachAsync(ordered, parallel, async (project, ct) =>
                {
                    if (_workspace.Generation != generation)
                    {
                        return;
                    }

                    await project.GetCompilationAsync(ct).ConfigureAwait(false);
                }).ConfigureAwait(false);
                if (_workspace.Generation == generation)
                {
                    _analysis.Release();
                    _log($"Workspace compilations of {ordered.Count} project(s) the open documents reference in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:0} ms.");
                    _trimmer.WorkDone();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _log($"Compiling the open documents' references failed: {ex.Message}");
            }
        }, CancellationToken.None);
    }

    // ------------------------------------------------------------------ helpers

    /// <param name="compilerDiagnostics">
    /// For one document: where the project has suppressors of compiler diagnostics (<see cref="Suppressors.Of"/>), the compiler's analyzer joins them, for
    /// <see cref="Suppressors.WithoutSuppressedAsync"/>; callers run the others without it. Never for
    /// <see cref="CompilationWithAnalyzers.GetAllDiagnosticsAsync(CancellationToken)"/>, which has the compiler's
    /// diagnostics already.
    /// </param>
    private CompilationWithAnalyzers? Analyzers(Project project, Compilation compilation, bool includeProject, bool includeIde, bool compilerDiagnostics = false)
    {
        var own = includeProject ? [.. project.AnalyzerReferences.SelectMany(r => r.GetAnalyzers(project.Language))] : ImmutableArray<DiagnosticAnalyzer>.Empty;
        var compiler = compilerDiagnostics && own.Any(a => a is DiagnosticSuppressor s && Suppressors.HidesCompilerDiagnostics(s, project.Language)) ? Suppressors.CompilerAnalyzer(project.Language) : null;
        var analyzers = own
            .Concat(includeIde ? Features.ProviderCatalog.IdeAnalyzers(project.Language) : [])
            .Concat(compiler is not null ? [compiler] : [])
            .ToImmutableArray();
        if (analyzers.IsEmpty)
        {
            return null;
        }

        var table = _analyzerTables.GetOrAdd((includeProject, includeIde, compiler is not null), _ => new ConditionalWeakTable<Compilation, CompilationWithAnalyzers>());
        return table.GetValue(compilation, c => c.WithAnalyzers(analyzers, AnalyzerOptions(project)));
    }

    /// <summary>One semantic model a tree of <paramref name="compilation"/>, for one pass's suppressors.</summary>
    private static Func<SyntaxTree, SemanticModel> SemanticModels(Compilation compilation)
    {
        var models = new System.Collections.Concurrent.ConcurrentDictionary<SyntaxTree, SemanticModel>();
        return tree => models.GetOrAdd(tree, t => compilation.GetSemanticModel(t));
    }

    /// <summary>The project's suppressors and the compiler's analyzer, for one pass's files (null: no such analyzer).</summary>
    private CompilationWithAnalyzers? SuppressingAnalyzers(Project project, Compilation compilation, ImmutableArray<DiagnosticSuppressor> suppressors) =>
        Suppressors.CompilerAnalyzer(project.Language) is { } compiler
            ? compilation.WithAnalyzers([.. suppressors, compiler], AnalyzerOptions(project))
            : null;

    private CompilationWithAnalyzersOptions AnalyzerOptions(Project project) => new(
        project.AnalyzerOptions,
        onAnalyzerException: (ex, analyzer, _) => _log($"Analyzer {analyzer.GetType().Name} failed: {ex.Message}"),
        concurrentAnalysis: true,
        logAnalyzerExecutionTime: false,
        reportSuppressedDiagnostics: false);

    // Converted first, then told apart: each message is formatted once (a span and its range name the same place).
    private static Diagnostic[] Convert(IEnumerable<RoslynDiagnostic> diagnostics, SyntaxTree tree) =>
        [.. diagnostics
            .Where(d => !d.IsSuppressed && d.Location.IsInSource && d.Location.SourceTree == tree)
            .Where(d => d.Severity != RoslynSeverity.Hidden || d.Descriptor.CustomTags.Contains(WellKnownDiagnosticTags.Unnecessary))
            .Select(Convert)
            .DistinctBy(d => (d.Code, d.Range, d.Message))];

    /// <summary>
    /// Diagnostics compared by value, their tags too: the record compares the tags' arrays by reference, so a file with
    /// a deprecated or unnecessary item was published again after every pass that compiled its project.
    /// </summary>
    internal sealed class DiagnosticComparer : IEqualityComparer<Diagnostic>
    {
        public static readonly DiagnosticComparer Instance = new();

        public bool Equals(Diagnostic? x, Diagnostic? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null && (x with { Tags = null }) == (y with { Tags = null })
                && (x.Tags ?? []).AsSpan().SequenceEqual(y.Tags ?? []));

        public int GetHashCode(Diagnostic obj) => (obj with { Tags = null }).GetHashCode();
    }

    private static Diagnostic Convert(RoslynDiagnostic diagnostic)
    {
        var tags = new List<int>();
        if (diagnostic.Descriptor.CustomTags.Contains(WellKnownDiagnosticTags.Unnecessary))
        {
            tags.Add(DiagnosticTag.Unnecessary);
        }

        if (diagnostic.Id is "CS0612" or "CS0618" or "CS0619")
        {
            tags.Add(DiagnosticTag.Deprecated);
        }

        var help = diagnostic.Descriptor.HelpLinkUri;
        return new Diagnostic(
            Positions.ToRange(diagnostic.Location.GetLineSpan().Span),
            diagnostic.Severity switch
            {
                RoslynSeverity.Error => DiagnosticSeverity.Error,
                RoslynSeverity.Warning => DiagnosticSeverity.Warning,
                RoslynSeverity.Info => DiagnosticSeverity.Information,
                _ => DiagnosticSeverity.Hint,
            },
            diagnostic.Id,
            diagnostic.Descriptor.Category == "Compiler" ? "csharp" : "analyzer",
            diagnostic.GetMessage(System.Globalization.CultureInfo.CurrentCulture))
        {
            CodeDescription = string.IsNullOrEmpty(help) ? null : new CodeDescription(help),
            Tags = tags.Count == 0 ? null : [.. tags],
        };
    }

    /// <summary>
    /// Cancels and disposes a pass's token source, on the thread pool: Cancel runs the pass's callbacks and
    /// continuations synchronously, which must not hold up the caller (for edits, the connection's dispatch loop) or run
    /// under <see cref="_gate"/>.
    /// </summary>
    private static void Cancel(CancellationTokenSource? source)
    {
        if (source is null)
        {
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                source.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            source.Dispose();
        });
    }

    public void Dispose()
    {
        _trimmer.Dispose();
        _lifetime.Cancel();
        lock (_gate)
        {
            foreach (var pass in _documentPasses.Values)
            {
                pass.Dispose();
            }

            _documentPasses.Clear();
            _backgroundPass?.Dispose();
        }

        _lifetime.Dispose();
    }
}
