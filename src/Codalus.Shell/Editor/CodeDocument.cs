using System.ComponentModel;
using AvaloniaEdit.Document;
using Codalus.LanguageServices.Protocol;
using Codalus.Shell.Infrastructure;
using Range = Codalus.LanguageServices.Protocol.Range;

namespace Codalus.Shell.Editor;

/// <summary>Edits of one document version, as LSP content changes (positions in the text before each change).</summary>
public sealed class CodeDocumentChangedEventArgs(int version, TextDocumentContentChangeEvent[] changes) : EventArgs
{
    public int Version { get; } = version;

    public TextDocumentContentChangeEvent[] Changes { get; } = changes;
}

/// <summary>
/// The text model of a file, shared by every view of it (tabs, split views). It keeps the file's encoding, BOM and
/// line endings, saves atomically, and notices changes on disk: an unmodified document reloads, a modified one raises
/// <see cref="ConflictDetected"/>. Edits are reported as LSP content changes, one <see cref="Version"/> per document
/// update, for the language service. UI thread only.
/// </summary>
public sealed class CodeDocument : ObservableObject, IDisposable
{
    /// <summary>The characters past which a file opens in large-file mode (VS Code's limit, 20 MB).</summary>
    public const int LargeFileCharacters = 20 * 1024 * 1024;

    /// <summary>The lines past which a file opens in large-file mode (VS Code's limit).</summary>
    public const int LargeFileLines = 300_000;

    private readonly List<TextDocumentContentChangeEvent> _pending = [];
    private FileSystemWatcher? _watcher;
    private DateTime _lastWrite;
    private long _lastLength;
    private bool _isDeletedOnDisk;
    private bool _isModified;
    private int _changeCheckScheduled;
    private int _saving;
    private bool _checkAfterSave;
    private Task _reload = Task.CompletedTask;
    private int _reloading;
    private bool _checkAfterReload;
    private bool _disposed;

    private CodeDocument(string path, string? uri, string text, TextFileFormat format, bool isReadOnly)
    {
        Path = path;
        Uri = uri ?? DocumentUris.FromPath(path);
        Name = System.IO.Path.GetFileName(path);
        Format = format;
        IsReadOnly = isReadOnly;
        Text = new TextDocument(text) { FileName = path };
        IsLarge = text.Length > LargeFileCharacters || Text.LineCount > LargeFileLines;
        Text.UndoStack.MarkAsOriginalFile();
        Text.UndoStack.PropertyChanged += OnUndoStackChanged;
        Text.Changing += OnChanging;
        Text.Changed += OnChanged;
        Text.UpdateFinished += (_, _) => Flush();
    }

    /// <summary>The file path (for a source-generated document: its virtual path).</summary>
    public string Path { get; }

    /// <summary>The LSP document URI.</summary>
    public string Uri { get; }

    public string Name { get; }

    public TextDocument Text { get; }

    public TextFileFormat Format { get; private set; }

    /// <summary>Generated documents are read-only.</summary>
    public bool IsReadOnly { get; }

    /// <summary>
    /// The file had more than <see cref="LargeFileCharacters"/> characters or <see cref="LargeFileLines"/> lines when it
    /// opened (M56, VS Code's limits): its editors have no colors, folding or CodeLens, and no language service gets it,
    /// which kept the window busy for seconds on such a file. Decided once, when it opens.
    /// </summary>
    public bool IsLarge { get; }

    /// <summary>The language service that owns this document (<c>csharp</c>), or null.</summary>
    public string? LanguageId
    {
        get => _languageId;
        set => SetField(ref _languageId, value);
    }

    private string? _languageId;

    /// <summary>Incremented once per document update; the language service sees the same numbers.</summary>
    public int Version { get; private set; } = 1;

    public bool IsModified
    {
        get => _isModified;
        private set
        {
            if (SetField(ref _isModified, value))
            {
                OnPropertyChanged(nameof(ShowsReadOnlyBar));
                if (value && !IsReadOnly)
                {
                    // The first edit since the last save: a file read-only on disk (a server workspace's, a checked-in file)
                    // is the source control's to make writable, or the user's (plugin API 1.6.0). Typing goes on meanwhile.
                    RefreshFileReadOnly();
                    if (IsFileReadOnly)
                    {
                        EditedWhileFileReadOnly?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }
    }

    /// <summary>
    /// The file on disk is read-only: its read-only attribute is set, or this user may not write it (a source control's
    /// file that isn't checked out). The document can still be edited; saving asks first.
    /// </summary>
    public bool IsFileReadOnly
    {
        get => _isFileReadOnly;
        private set
        {
            if (SetField(ref _isFileReadOnly, value))
            {
                OnPropertyChanged(nameof(ShowsReadOnlyBar));
            }
        }
    }

    private bool _isFileReadOnly;

    /// <summary>The source control is being asked to make the file writable (a check-out): the bar waits for its answer.</summary>
    public bool IsPreparingEdit
    {
        get => _isPreparingEdit;
        set
        {
            if (SetField(ref _isPreparingEdit, value))
            {
                OnPropertyChanged(nameof(ShowsReadOnlyBar));
            }
        }
    }

    private bool _isPreparingEdit;

    /// <summary>The editor's bar saying the file is read-only shows: the document was edited and its file is still read-only.</summary>
    public bool ShowsReadOnlyBar => IsModified && IsFileReadOnly && !IsPreparingEdit;

    /// <summary>The document was edited while its file is read-only on disk (the first edit since it was saved or opened).</summary>
    public event EventHandler? EditedWhileFileReadOnly;

    /// <summary>Reads whether the file is read-only on disk again (after a check-out, or before a save).</summary>
    public void RefreshFileReadOnly()
    {
        if (IsReadOnly || Remote is not null)
        {
            return;
        }

        try
        {
            var info = new FileInfo(Path);
            IsFileReadOnly = info.Exists && info.IsReadOnly;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Make Writable: clears the file's read-only attribute (on Linux and macOS, gives its owner write permission).</summary>
    public void MakeWritable()
    {
        var info = new FileInfo(Path);
        if (info.Exists && info.IsReadOnly)
        {
            info.IsReadOnly = false;
        }

        RefreshFileReadOnly();
    }

    /// <summary>The file was deleted (or moved) outside the editor while the document is open.</summary>
    public bool IsDeletedOnDisk
    {
        get => _isDeletedOnDisk;
        private set => SetField(ref _isDeletedOnDisk, value);
    }

    /// <summary>Raised after each document update with the edits it made.</summary>
    public event EventHandler<CodeDocumentChangedEventArgs>? ContentChanged;

    /// <summary>The file changed on disk while the document has unsaved changes.</summary>
    public event EventHandler? ConflictDetected;

    /// <summary>The document was reloaded from disk.</summary>
    public event EventHandler? Reloaded;

    public event EventHandler? Saved;

    /// <summary>
    /// Reads a file into a new document. Opened from the UI thread, the text is decoded and its lines indexed off it (a
    /// 20 MB file took a few hundred milliseconds there), and the document is handed to the UI thread when it's ready.
    /// </summary>
    public static async Task<CodeDocument> OpenAsync(string path, CancellationToken cancellationToken)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            return await ReadAsync(path, owner: null, cancellationToken).ConfigureAwait(true);
        }

        var owner = Thread.CurrentThread;
        return await Task.Run(() => ReadAsync(path, owner, cancellationToken), cancellationToken).ConfigureAwait(true);
    }

    private static async Task<CodeDocument> ReadAsync(string path, Thread? owner, CancellationToken cancellationToken)
    {
        var (text, format) = await TextFiles.ReadAsync(path, cancellationToken).ConfigureAwait(owner is null);
        var document = new CodeDocument(path, null, text, format, isReadOnly: false);
        document.RememberFileState();
        document.Watch();
        if (owner is not null)
        {
            document.Text.SetOwnerThread(owner); // AvaloniaEdit checks every access against the thread that built it
        }

        return document;
    }

    /// <summary>A file that doesn't exist yet (e.g. settings.json), saved on first save.</summary>
    public static CodeDocument Create(string path, string text) => new(path, null, text, TextFileFormat.Default, isReadOnly: false);

    /// <summary>A read-only document with text from somewhere else (a source generator, a decompiled assembly).</summary>
    public static CodeDocument ReadOnly(string path, string uri, string text, string label) =>
        new(path, uri, text, TextFileFormat.Default, isReadOnly: true) { ReadOnlyLabel = label };

    /// <summary>Why a read-only document is read-only, shown in its tab (<c>generated</c>, <c>decompiled</c>).</summary>
    public string? ReadOnlyLabel { get; private init; }

    /// <summary>
    /// Applies LSP edits (positions in the current text) as one undoable change. Returns false when they overlap.
    /// Edits near each other are one document change (<see cref="DocumentEdits"/>): Format Document's thousands of edits
    /// ran every change handler once each.
    /// </summary>
    public bool ApplyEdits(IEnumerable<LanguageServices.Protocol.TextEdit> edits)
    {
        // Inserts at the same position keep their order, as LSP has them appear in the text.
        var spans = edits
            .Select(e =>
            {
                var start = OffsetAt(e.Range.Start);
                return (Offset: start, Length: OffsetAt(e.Range.End) - start, Text: e.NewText);
            })
            .OrderBy(e => e.Offset)
            .ThenBy(e => e.Length)
            .ToList();
        for (var i = 1; i < spans.Count; i++)
        {
            if (spans[i].Offset < spans[i - 1].Offset + spans[i - 1].Length)
            {
                return false;
            }
        }

        DocumentEdits.Apply(Text, spans);
        return true;
    }

    // ------------------------------------------------------------------ edits → LSP changes

    private void OnChanging(object? sender, DocumentChangeEventArgs e)
    {
        // A group's edited range: a group over most of a long document replaces all of it (DocumentEdits).
        var (offset, removal, insertion) = DocumentEdits.EditedSpan(e);
        var start = PositionAt(offset);
        var end = removal == 0 ? start : PositionAt(offset + removal);
        var text = e.InsertedText.Text;
        _pending.Add(new TextDocumentContentChangeEvent(new Range(start, end), insertion == text.Length ? text : text.Substring(offset - e.Offset, insertion)));
    }

    private void OnChanged(object? sender, DocumentChangeEventArgs e)
    {
        if (!Text.IsInUpdate)
        {
            Flush();
        }
    }

    private void Flush()
    {
        if (_pending.Count == 0)
        {
            return;
        }

        var changes = _pending.ToArray();
        _pending.Clear();
        Version++;
        ContentChanged?.Invoke(this, new CodeDocumentChangedEventArgs(Version, changes));
    }

    /// <summary>The LSP position (zero-based line, UTF-16 character) of an offset.</summary>
    public Position PositionAt(int offset)
    {
        var line = Text.GetLineByOffset(Math.Clamp(offset, 0, Text.TextLength));
        return new Position(line.LineNumber - 1, offset - line.Offset);
    }

    /// <summary>The offset of an LSP position, clamped to the document.</summary>
    public int OffsetAt(Position position)
    {
        if (position.Line >= Text.LineCount)
        {
            return Text.TextLength;
        }

        var line = Text.GetLineByNumber(Math.Max(1, position.Line + 1));
        return line.Offset + Math.Clamp(position.Character, 0, line.Length);
    }

    private void OnUndoStackChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UndoStack.IsOriginalFile))
        {
            IsModified = !Text.UndoStack.IsOriginalFile;
        }
    }

    // ------------------------------------------------------------------ saving and reloading

    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (IsReadOnly)
        {
            return;
        }

        // While the file is written the watcher sees the new time before it is remembered; its check waits for the save
        // (a save awaited at a low priority, as the smoke test's, could otherwise be reported as a change on disk).
        _saving++;
        try
        {
            await TextFiles.WriteAsync(Path, Text.Text, Format, cancellationToken).ConfigureAwait(true);
            RememberFileState();
            Text.UndoStack.MarkAsOriginalFile();
            IsDeletedOnDisk = false;
        }
        finally
        {
            if (--_saving == 0 && _checkAfterSave)
            {
                _checkAfterSave = false;
                ScheduleCheck(); // a change from elsewhere during the save is still seen
            }
        }

        if (_watcher is null)
        {
            Watch();
        }

        Saved?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Replaces the text with the file's (one undoable change, so the language service sees an edit): only the part that
    /// differs (<see cref="Edits"/>). A log being written is reloaded at each write, and replacing all of it rebuilt every
    /// editor's lines and sent the language service the whole text each time (M56); now that's what was appended. Reloads
    /// run one at a time, each against the text the one before left.
    /// </summary>
    public Task ReloadAsync(CancellationToken cancellationToken) => QueueReload(fromWatcher: false, cancellationToken);

    private Task QueueReload(bool fromWatcher, CancellationToken cancellationToken)
    {
        var reload = ReloadAfterAsync(_reload, fromWatcher, cancellationToken);
        _reload = reload;
        return reload;
    }

    private async Task ReloadAfterAsync(Task previous, bool fromWatcher, CancellationToken cancellationToken)
    {
        _reloading++;
        try
        {
            await Task.WhenAny(previous).ConfigureAwait(true); // its failure is its own caller's
            await ReloadNowAsync(fromWatcher, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            if (--_reloading == 0 && _checkAfterReload)
            {
                _checkAfterReload = false;
                ScheduleCheck(); // the file changed again while it was read: checked against what that read remembered
            }
        }
    }

    private async Task ReloadNowAsync(bool fromWatcher, CancellationToken cancellationToken)
    {
        // Off the UI thread: the file's time and size (taken before it's read, so a write during the read is seen at the
        // next check), the read, the decoding and what differs from the text now.
        var version = Version;
        var snapshot = Text.CreateSnapshot();
        var path = Path;
        var (state, format, text, edits) = await Task.Run(
            async () =>
            {
                var files = Workbench.FileSystem.FileSystems.For(path);
                var state = await files.StatAsync(path, cancellationToken).ConfigureAwait(false);
                var (text, format) = TextFiles.Decode(await files.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
                return (state, format, text, Edits(snapshot.Text, text));
            },
            cancellationToken).ConfigureAwait(true);
        (_lastWrite, _lastLength) = state.Exists ? (state.ModifiedUtc, state.Size) : (default, -1);
        if (Version != version)
        {
            if (fromWatcher && IsModified)
            {
                ConflictDetected?.Invoke(this, EventArgs.Empty); // typed into while the file was read: not overwritten
                return;
            }

            edits = [(0, Text.TextLength, text)]; // changed while the file was read: all of it, as asked
        }

        Format = format;
        OnPropertyChanged(nameof(Format));
        if (edits.Count > 0)
        {
            DocumentEdits.Apply(Text, edits); // one change: the lines whose text stayed keep their anchors
        }

        Text.UndoStack.MarkAsOriginalFile();
        IsDeletedOnDisk = false;
        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// What turns <paramref name="before"/> into <paramref name="after"/>: the text between their common start and end,
    /// widened so it never starts or ends between a "\r" and its "\n", or inside a surrogate pair. A range ending between
    /// "\r" and "\n" (line endings changed on disk) is a position past its line's end, which language services clamp to
    /// the line's end: their copy would keep a "\r" the editor no longer has.
    /// </summary>
    internal static (int Start, int Removed, string Inserted) Difference(string before, string after)
    {
        var start = before.AsSpan().CommonPrefixLength(after);
        var end = 0;
        var most = Math.Min(before.Length, after.Length) - start;
        while (end < most && before[before.Length - end - 1] == after[after.Length - end - 1])
        {
            end++;
        }

        if (start > 0 && start < before.Length && IsPair(before[start - 1], before[start]))
        {
            start--;
        }

        var removedEnd = before.Length - end;
        if (end > 0 && removedEnd > start && IsPair(before[removedEnd - 1], before[removedEnd]))
        {
            end--;
        }

        return (start, before.Length - start - end, after[start..(after.Length - end)]);

        static bool IsPair(char first, char second) => (first == '\r' && second == '\n') || (char.IsHighSurrogate(first) && char.IsLowSurrogate(second));
    }

    /// <summary>
    /// The edits that turn <paramref name="before"/> into <paramref name="after"/> (offsets in <paramref name="before"/>,
    /// ascending): the <see cref="Difference"/>, with each of its lines whose text stayed at either end kept and only its
    /// line break replaced. As one replace, a change of the line endings on disk (git's core.autocrlf, a formatter) ran
    /// from line 1's end to the file's, and every anchor in it, each breakpoint, bookmark and pinned data tip, ended on
    /// line 1 (the Windows smoke, 2026-11-20).
    /// </summary>
    internal static List<(int Offset, int Length, string Text)> Edits(string before, string after)
    {
        var (start, removed, inserted) = Difference(before, after);
        if (removed == 0 || inserted.Length == 0)
        {
            return removed == 0 && inserted.Length == 0 ? [] : [(start, removed, inserted)];
        }

        var old = Lines(before, start, start + removed);
        var now = Lines(after, start, start + inserted.Length);
        var front = 0;
        while (front < old.Count && front < now.Count && SameText(before, old[front], after, now[front]))
        {
            front++;
        }

        var back = 0;
        while (back < old.Count - front && back < now.Count - front && SameText(before, old[^(back + 1)], after, now[^(back + 1)]))
        {
            back++;
        }

        var edits = new List<(int Offset, int Length, string Text)>();
        for (var i = 0; i < front; i++)
        {
            Break(old[i], now[i]);
        }

        var (oldFrom, oldTo) = (front < old.Count ? old[front].Start : start + removed, back > 0 ? old[^back].Start : start + removed);
        var (nowFrom, nowTo) = (front < now.Count ? now[front].Start : start + inserted.Length, back > 0 ? now[^back].Start : start + inserted.Length);
        if (oldTo > oldFrom || nowTo > nowFrom)
        {
            edits.Add((oldFrom, oldTo - oldFrom, after[nowFrom..nowTo]));
        }

        for (var i = back; i > 0; i--)
        {
            Break(old[^i], now[^i]);
        }

        return edits;

        void Break((int Start, int End, int BreakEnd) was, (int Start, int End, int BreakEnd) now)
        {
            if (!before.AsSpan(was.End, was.BreakEnd - was.End).SequenceEqual(after.AsSpan(now.End, now.BreakEnd - now.End)))
            {
                edits.Add((was.End, was.BreakEnd - was.End, after[now.End..now.BreakEnd]));
            }
        }

        static bool SameText(string a, (int Start, int End, int BreakEnd) x, string b, (int Start, int End, int BreakEnd) y) =>
            a.AsSpan(x.Start, x.End - x.Start).SequenceEqual(b.AsSpan(y.Start, y.End - y.Start));

        // The lines of text[from..to]: each one's text, then its line break (none for the last when to isn't after one).
        static List<(int Start, int End, int BreakEnd)> Lines(string text, int from, int to)
        {
            var lines = new List<(int Start, int End, int BreakEnd)>();
            var i = from;
            while (i < to)
            {
                var lineStart = i;
                var next = text.AsSpan(i, to - i).IndexOfAny('\r', '\n');
                i = next < 0 ? to : i + next;
                var end = i;
                if (i < to)
                {
                    i += text[i] == '\r' && i + 1 < to && text[i + 1] == '\n' ? 2 : 1;
                }

                lines.Add((lineStart, end, i));
            }

            return lines;
        }
    }

    public void SetLineEnding(string lineEnding)
    {
        Format = Format with { LineEnding = lineEnding };
        OnPropertyChanged(nameof(Format));
    }

    private void RememberFileState()
    {
        if (Remote is { } remote)
        {
            // A remote window's file (M21): the server's time and size, once they arrive.
            _ = remote.StatAsync(Path, CancellationToken.None).ContinueWith(
                t => Ui.Post(() => (_lastWrite, _lastLength) = t.IsCompletedSuccessfully && t.Result.Exists ? (t.Result.ModifiedUtc, t.Result.Size) : (default, -1)),
                TaskScheduler.Default);
            return;
        }

        try
        {
            var info = new FileInfo(Path);
            (_lastWrite, _lastLength) = info.Exists ? (info.LastWriteTimeUtc, info.Length) : (default, -1);
            if (!IsReadOnly)
            {
                _isFileReadOnly = info.Exists && info.IsReadOnly; // raised from the UI thread by RefreshFileReadOnly
            }
        }
        catch (IOException)
        {
        }
    }

    /// <summary>The remote file system of a remote window's file (M21), or null for a file here.</summary>
    private Workbench.FileSystem.IFileSystemProvider? Remote =>
        Workbench.FileSystem.FileSystems.For(Path) is { IsRemote: true } remote ? remote : null;

    private IDisposable? _remoteWatch;

    private void Watch()
    {
        if (!IsReadOnly && Remote is { } remote)
        {
            _remoteWatch ??= remote.Watch(Path, recursive: false, _ => ScheduleCheck());
            return;
        }

        if (IsReadOnly || System.IO.Path.GetDirectoryName(Path) is not { } directory || !Directory.Exists(directory))
        {
            return;
        }

        _watcher = new FileSystemWatcher(directory, System.IO.Path.GetFileName(Path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
        };
        _watcher.Changed += (_, _) => ScheduleCheck();
        _watcher.Created += (_, _) => ScheduleCheck();
        _watcher.Deleted += (_, _) => ScheduleCheck();
        _watcher.Renamed += (_, _) => ScheduleCheck();
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Watcher events come in bursts on other threads; check once, on the UI thread, after they settle.</summary>
    private void ScheduleCheck()
    {
        if (Interlocked.Exchange(ref _changeCheckScheduled, 1) == 0)
        {
            _ = Task.Delay(200).ContinueWith(_ => Ui.Post(CheckFile), TaskScheduler.Default);
        }
    }

    private void CheckFile()
    {
        Interlocked.Exchange(ref _changeCheckScheduled, 0);
        if (_disposed)
        {
            return;
        }

        if (Remote is { } remote)
        {
            _ = remote.StatAsync(Path, CancellationToken.None).ContinueWith(
                t =>
                {
                    if (t.IsCompletedSuccessfully)
                    {
                        Ui.Post(() => OnFileState(t.Result.Exists, t.Result.ModifiedUtc, t.Result.Size));
                    }
                },
                TaskScheduler.Default);
            return;
        }

        FileInfo info;
        try
        {
            info = new FileInfo(Path);
        }
        catch (IOException)
        {
            return;
        }

        OnFileState(info.Exists, info.Exists ? info.LastWriteTimeUtc : default, info.Exists ? info.Length : -1);
    }

    private void OnFileState(bool exists, DateTime lastWrite, long length)
    {
        if (_saving > 0)
        {
            _checkAfterSave = true; // our own save is writing the file: checked again once its state is remembered
            return;
        }

        if (_reloading > 0)
        {
            _checkAfterReload = true; // one read at a time: checked again once the one under way is in
            return;
        }

        if (!exists)
        {
            IsDeletedOnDisk = true;
            return;
        }

        IsDeletedOnDisk = false;
        if (lastWrite == _lastWrite && length == _lastLength)
        {
            return; // our own save, or a touch
        }

        if (IsModified)
        {
            RememberFileState();
            ConflictDetected?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            _ = ReloadSafelyAsync();
        }
    }

    private async Task ReloadSafelyAsync()
    {
        try
        {
            await QueueReload(fromWatcher: true, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still being written; the next change event retries.
        }
    }

    /// <summary>
    /// Stops watching the file and drops the handlers: a check posted before (its watcher saw a write) still runs later,
    /// and through them it would hold their owners, the shell among them.
    /// </summary>
    public void Dispose()
    {
        _disposed = true;
        ContentChanged = null;
        ConflictDetected = null;
        Reloaded = null;
        Saved = null;
        _watcher?.Dispose();
        _watcher = null;
        _remoteWatch?.Dispose();
        _remoteWatch = null;
    }
}
