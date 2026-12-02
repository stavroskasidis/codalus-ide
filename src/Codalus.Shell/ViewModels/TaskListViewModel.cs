using System.Text.RegularExpressions;
using Codalus.LanguageServices.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.ViewModels;

/// <summary>A comment task: its token (TODO, HACK…), its text, and where it is.</summary>
public sealed record TaskRow(string Token, string Text, string Path, int Line)
{
    public string File => System.IO.Path.GetFileName(Path);

    public string AccessibleName => Localizer.Format("msg.taskList.rowName", "{0}: {1}, {2} line {3}", Token, Text, File, Line);
}

/// <summary>
/// The Task List (M12b): comments starting with a task token (setting <c>taskList.tokens</c>, by default <c>TODO</c>,
/// <c>HACK</c>, <c>UNDONE</c>) in the solution's files, unsaved text included. Scans on the thread pool when it opens
/// and on Refresh, the files listed there too (<paramref name="files"/>: those that exist, and the open ones' texts);
/// a filter narrows by text or file.
/// </summary>
public sealed class TaskListViewModel(Func<CancellationToken, Task<FilesToSearch>> files, Func<IReadOnlyList<string>> tokens, Func<string, Position, Task> open) : ObservableObject, IDisposable
{
    public const string ToolWindowId = "taskList";
    private const int MaxTasks = 5000;
    private static readonly HashSet<string> s_textExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".vb", ".fs", ".fsx", ".csx", ".razor", ".cshtml", ".xaml", ".axaml", ".xml", ".csproj", ".vbproj", ".fsproj", ".props", ".targets",
        ".js", ".ts", ".tsx", ".jsx", ".css", ".scss", ".html", ".json", ".jsonc", ".yml", ".yaml", ".ps1", ".sh", ".py", ".sql", ".md",
    };

    private readonly List<TaskRow> _all = [];
    private CancellationTokenSource? _scan;
    private string _filter = string.Empty;
    private string _summary = string.Empty;
    private bool _scanned;

    public ResettableCollection<TaskRow> Rows { get; } = [];

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetField(ref _filter, value ?? string.Empty))
            {
                Apply();
            }
        }
    }

    public string Summary
    {
        get => _summary;
        private set => SetField(ref _summary, value);
    }

    /// <summary>Scans once, when the window first shows.</summary>
    public void EnsureScanned()
    {
        if (!_scanned)
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>
    /// Scans the solution's files again, in place of a scan still running: a newer refresh cancels this one, whose results
    /// are then dropped. Each call owns its token source and disposes it when it ends (disposed by the next call, a scan
    /// whose listing ended later threw reading its token).
    /// </summary>
    public async Task RefreshAsync()
    {
        _scanned = true;
        _scan?.Cancel();
        using var cts = new CancellationTokenSource();
        _scan = cts;
        var token = cts.Token;
        try
        {
            var words = tokens().Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => Regex.Escape(t.Trim())).ToList();
            if (words.Count == 0)
            {
                _all.Clear();
                Apply();
                return;
            }

            // A comment marker, then a token as a whole word: // TODO: x, /* HACK x, # UNDONE x, <!-- TODO x, ' TODO x.
            var regex = new Regex(@"(?://+|/\*+|#|<!--|'|\*)\s*(" + string.Join('|', words) + @")\b[:\s-]*(.*)$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

            // Any of the tokens as a word: most files and lines have none, and are skipped without a string per line.
            var anyToken = new Regex("(" + string.Join('|', words) + @")\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
            Summary = Localizer.Get("msg.taskList.listingFiles", "Listing the solution's files…");
            var (all, texts) = await files(token).ConfigureAwait(true);
            var paths = await Task.Run(() => all.Where(f => s_textExtensions.Contains(System.IO.Path.GetExtension(f))).ToList(), token).ConfigureAwait(true);
            if (token.IsCancellationRequested)
            {
                return; // a newer refresh shows its own
            }

            Summary = Localizer.Format("msg.taskList.scanningFiles", "Scanning {0} files…", paths.Count);
            var found = await Task.Run(() => Scan(paths, texts, regex, anyToken, token), token).ConfigureAwait(true);
            if (token.IsCancellationRequested)
            {
                return;
            }

            _all.Clear();
            _all.AddRange(found);
            Apply();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (_scan == cts)
            {
                _scan = null;
            }
        }
    }

    internal static List<TaskRow> Scan(List<string> paths, IReadOnlyDictionary<string, string> texts, Regex regex, Regex anyToken, CancellationToken cancellationToken)
    {
        var rows = new List<TaskRow>();
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string text;
            try
            {
                text = texts.TryGetValue(path, out var open) ? open : File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            if (!anyToken.IsMatch(text))
            {
                continue;
            }

            var line = 0;
            for (var start = 0; start <= text.Length;)
            {
                var newline = text.IndexOf('\n', start);
                var end = newline < 0 ? text.Length : newline;
                line++;
                var span = text.AsSpan(start, end - start);
                start = end + 1;
                if (anyToken.IsMatch(span) && regex.Match(span.ToString()) is { Success: true } match)
                {
                    var token = match.Groups[1].Value.ToUpperInvariant();
                    var description = match.Groups[2].Value.Replace("*/", string.Empty, StringComparison.Ordinal).Replace("-->", string.Empty, StringComparison.Ordinal).Trim();
                    rows.Add(new TaskRow(token, description.Length == 0 ? Localizer.Get("msg.taskList.noDescription", "(no description)") : description, path, line));
                    if (rows.Count >= MaxTasks)
                    {
                        return rows;
                    }
                }
            }
        }

        return rows;
    }

    private void Apply()
    {
        // One reset: a row at a time raised a change for each, up to 5,000 per keystroke in the filter.
        Rows.Reset(_all.Where(r => _filter.Length == 0 || r.Text.Contains(_filter, StringComparison.OrdinalIgnoreCase) || r.File.Contains(_filter, StringComparison.OrdinalIgnoreCase) || r.Token.Equals(_filter, StringComparison.OrdinalIgnoreCase)));
        Summary = _all.Count == 0 ? Localizer.Get("msg.taskList.noTasks", "No tasks in the solution's files.")
            : Rows.Count < _all.Count ? Localizer.Format("msg.taskList.tasksShown", "{0} task(s), {1} shown.", _all.Count, Rows.Count)
            : Localizer.Format("msg.taskList.tasks", "{0} task(s).", _all.Count);
    }

    public Task OpenAsync(TaskRow row) => open(row.Path, new Position(row.Line - 1, 0));

    public void Dispose() => _scan?.Cancel(); // the refresh it belongs to disposes it
}
