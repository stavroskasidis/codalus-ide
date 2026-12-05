using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Codalus.LanguageServices.Client;
using Codalus.LanguageServices.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Controls;
using Codalus.Shell.Editor.IntelliSense;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.Git;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Editor;

/// <summary>Caret position and selection, for the status bar.</summary>
public sealed record CaretInfo(int Line, int Column, int SelectionLength, int Carets);

/// <summary>Text pasted into an editor: where it went in the document, and the clipboard's text.</summary>
public sealed record PastedText(int Offset, int Length, string Text);

/// <summary>
/// Everything one editor view does on top of AvaloniaEdit: options and theme, semantic highlighting of the visible
/// range, squiggles, folding, completion, signature help, Quick Info, reference and bracket highlights, multiple
/// carets, find/replace and navigation. Language features go through the document's language service client; all of
/// it is asynchronous and cancellable, and responses for an older document version are dropped. UI thread only.
/// </summary>
public sealed partial class CodeEditorController : IDisposable
{
    private const int TokenMarginLines = 60;
    private static readonly TimeSpan s_editDelay = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan s_scrollDelay = TimeSpan.FromMilliseconds(30);
    private static readonly TimeSpan s_caretDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan s_hoverDelay = TimeSpan.FromMilliseconds(450);

    private readonly CodeEditorDocument _dockable;
    private readonly IEditorServices _services;
    private readonly Popup _hoverPopup;
    private readonly SemanticColorizer _colorizer = new();
    private readonly DiagnosticMarkers _markers;
    private readonly DefinitionLink _link;
    private readonly HighlightRenderer _highlights;
    private readonly FoldingManager _folding;
    private readonly FindWidget _search;
    private readonly MultiCaretController _multiCaret;
    private readonly DispatcherTimer _hoverTimer;
    private readonly BreakpointMargin _breakpointMargin;
    private readonly DebugLineRenderer _debugLines;
    private readonly PerfTipRenderer _perfTip;
    private readonly InlineValuesRenderer _inlineValues;
    private IReadOnlyList<InlineValueLine> _inlineValueLines = [];
    private Dictionary<string, string> _lastInlineValues = new(StringComparer.Ordinal);
    private CancellationTokenSource? _inlineValuesLoad;
    private readonly Popup? _exceptionPopup;
    private StopInfo? _exceptionShownFor;
    private readonly GitChangeMargin _gitMargin = new();
    private readonly TestMargin _testMargin;
    private readonly HttpRequestMargin _httpMargin;
    private readonly BenchmarkMargin _benchmarkMargin;
    private readonly CoverageMargin _coverageMargin;
    private readonly HotLineMargin _hotLineMargin;
    private readonly EditorInsights _insights;
    private readonly LongLineCutter _longLines;
    private readonly BookmarkMargin _bookmarkMargin;
    private readonly DispatcherTimer _gitTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private BlameMargin? _blameMargin;
    private string? _indexText;
    private string? _indexLinesOf; // the index text _indexLines were split from
    private string[]? _indexLines;
    private bool _indexLoaded;
    private string? _indexKey; // what the status knew the index version read by (IndexKey)
    private bool _indexMayHaveChanged; // the repository's index changed since it was read
    private bool _gitMarkersWhenShown; // the change markers' refresh waits for the editor to be shown
    private CancellationTokenSource? _gitCts;
    private CancellationTokenSource? _tokensCts;
    private CancellationTokenSource? _foldingCts;
    private CancellationTokenSource? _highlightCts;
    private CancellationTokenSource? _completionCts;
    private CancellationTokenSource? _signatureCts;
    private CancellationTokenSource? _hoverCts;
    private CompletionPopup? _completion;
    private readonly InlineSuggestions _inline;
    private readonly NextEditSuggestions _nextEdit;
    private SignatureHelpPopup? _signature;
    private Point _hoverPoint;

    /// <summary>The symbol Quick Info describes, when the pointer opened it on one: the pointer on it keeps Quick Info.</summary>
    private (int Start, int End)? _quickInfoSymbol;

    /// <summary>The closest the pointer came to Quick Info since it opened (null: not measured yet).</summary>
    private double? _quickInfoClosest;

    /// <summary>The text view's scroll offset when Quick Info opened: Quick Info is placed against the text.</summary>
    private Vector _quickInfoScroll;

    /// <summary>The data tip's cascade while the hover shows one (D44).</summary>
    private DataTipCascade? _dataTip;

    /// <summary>Where the hover's data tip's expression starts, and its line's top and height when the tip was last placed.</summary>
    private (TextViewPosition Start, Point Top, double Height) _dataTipPlace;

    /// <summary>Quick Info's last decisions (asked, refused and why, opened, closed and why), for a test's failure message.</summary>
    private readonly Queue<string> _quickInfoTrace = new();
    private DocumentOptions? _documentOptions;
    private readonly bool _attached;
    private readonly bool _inDiff;
    private bool _disposed;
    private (int Version, HashSet<int> Requested) _pinnedTokens = (0, []);
    private TokensRequest? _tokensInFlight;
    private bool _tokensAgain;

    /// <summary>The semantic tokens request the language service is answering: its client, document version and window of lines.</summary>
    private sealed record TokensRequest(LanguageHostClient Client, int Version, int Start, int End);

    /// <param name="inDiff">
    /// A side of a diff document the editor owns (ADR 0008): the diff draws the line numbers, the change signs, the
    /// CodeLens rows and the folded runs of Summary itself, so this editor leaves out its own gutters, its CodeLens
    /// and the language service's folding, and the two sides stay row for row aligned.
    /// </param>
    public CodeEditorController(TextEditor editor, CodeEditorDocument dockable, IEditorServices services, Popup hoverPopup, bool attach = true, Popup? exceptionPopup = null, bool inDiff = false)
    {
        _inDiff = inDiff;
        _exceptionPopup = exceptionPopup;
        Editor = editor;
        _dockable = dockable;
        _services = services;
        _hoverPopup = hoverPopup;

        // Closed, Quick Info lets go of its content: nothing in it (a link's tooltip) opens against a closed popup.
        _hoverPopup.Closed += OnHoverClosed;
        var document = Model.Text;
        _markers = new DiagnosticMarkers(document);
        _highlights = new HighlightRenderer(document);

        editor.Document = document;
        editor.IsReadOnly = Model.IsReadOnly;
        var view = editor.TextArea.TextView;
        view.LineTransformers.Add(_colorizer);
        view.LineTransformers.Add(_markers);
        _link = new DefinitionLink(editor, DefinitionsAtAsync);
        view.LineTransformers.Add(_link);
        view.BackgroundRenderers.Add(_highlights);
        view.BackgroundRenderers.Add(_markers);
        _breakpointMargin = new BreakpointMargin(() => Model.Path, services.Debugger.Breakpoints, CurrentDebugLine, relocate: attach)
        {
            RunToLine = line => services.Debugger.State == DebugState.Stopped && !_disposed ? services.RunToLineAsync(Model.Path, line) : null,
            ShowMenu = (line, anchor) => services.ShowBreakpointMenu(Model.Path, line, anchor),
        };
        _testMargin = new TestMargin(() => Model.Path, services.Tests, services.ShowTestMenu);
        _httpMargin = new HttpRequestMargin(() => Model.LanguageId == "http", line => services.SendHttpRequestAsync(Model.Path, Model.Text.Text, line));
        _benchmarkMargin = new BenchmarkMargin(() => Model.Path, services.Benchmarks, services.RunBenchmarkAsync);
        _bookmarkMargin = new BookmarkMargin(document, () => Model.Path, services.Bookmarks);
        if (!inDiff)
        {
            editor.TextArea.LeftMargins.Insert(0, _breakpointMargin);
            editor.TextArea.LeftMargins.Insert(1, _testMargin);
            editor.TextArea.LeftMargins.Insert(1, _httpMargin);
            editor.TextArea.LeftMargins.Insert(1, _benchmarkMargin);
            editor.TextArea.LeftMargins.Insert(1, _bookmarkMargin);
        }

        editor.TextArea.ContextRequested += OnContextRequested;
        _debugLines = new DebugLineRenderer(() => Model.Path, services.Debugger.Breakpoints, CurrentDebugLine);
        view.BackgroundRenderers.Insert(0, _debugLines);
        _perfTip = new PerfTipRenderer(CurrentDebugLine, () => services.Debugger.CurrentStop?.Elapsed, () => services.Options.PerfTips);
        view.BackgroundRenderers.Add(_perfTip);
        _inlineValues = new InlineValuesRenderer(() => _inlineValueLines, () => services.Options.PerfTips ? CurrentDebugLine() : null);
        view.BackgroundRenderers.Add(_inlineValues);
        PinLayer = new PinnedDataTipLayer(editor, services, () => Model.Path, relocate: attach);
        services.Debugger.StateChanged += OnDebuggerChanged;
        services.Debugger.FrameChanged += OnDebuggerChanged;
        services.Debugger.Stopped += OnDebuggerStopped;
        _coverageMargin = new CoverageMargin(() => Model.Path, services.Tests.Coverage);
        _hotLineMargin = new HotLineMargin(() => Model.Path, services.HotLines);
        if (!inDiff)
        {
            editor.TextArea.LeftMargins.Add(_gitMargin);
            editor.TextArea.LeftMargins.Add(_coverageMargin);
            editor.TextArea.LeftMargins.Insert(0, _hotLineMargin);
        }

        _gitTimer.Tick += OnGitTimer;
        services.Git.IndexChanged += OnGitIndexChanged;
        document.TextChanged += OnGitTextChanged;
        _gitTimer.Start();
        _insights = new EditorInsights(editor, () => Model, () => Client, services, lenses: !inDiff);
        if (!inDiff)
        {
            editor.TextArea.LeftMargins.Insert(2, _insights.Margin);
        }
        _longLines = new LongLineCutter(editor.TextArea, () => ResourceBrush("Shell.Editor.InlayHint.Foreground"));
        view.LineTransformers.Add(_longLines);
        _folding = FoldingManager.Install(editor.TextArea);
        _insights.IsFoldedAway = offset => _folding.GetFoldingsContaining(offset).Any(f => f.IsFolded && f.StartOffset < offset && offset < f.EndOffset);
        _search = new FindWidget(editor, services, () => Model.Path);
        _multiCaret = new MultiCaretController(editor.TextArea);
        _inline = new InlineSuggestions(editor, () => Model, () => services.AiCompletions, () => _completion is not null, InlineSuggestionBrush, services.ShowMessage);
        _nextEdit = new NextEditSuggestions(editor, () => Model, () => services.AiNextEdit, () => _completion is not null || _inline.IsVisible, () => ResourceBrush("Shell.Info"));
        _hoverTimer = new DispatcherTimer { Interval = s_hoverDelay };
        _hoverTimer.Tick += OnHoverTimer;
        _hoverPopup.Closed += OnQuickInfoClosed;

        ApplyOptions();
        ApplyTheme();
        _services.Options.PropertyChanged += OnOptionsChanged;
        editor.TextArea.TextPasted += OnTextPasted;
        _services.ThemeChanged += OnThemeChanged;
        _services.Diagnostics.Changed += OnDiagnosticsChanged;
        Model.ContentChanged += OnContentChanged;
        Model.Reloaded += OnReloaded;
        Model.PropertyChanged += OnModelPropertyChanged;
        document.Changing += OnDocumentChanging;
        view.ScrollOffsetChanged += OnViewChanged;
        view.ScrollOffsetChanged += OnViewScrolled;
        view.VisualLinesChanged += OnViewChanged;
        view.VisualLinesChanged += OnDataTipLinesChanged;
        editor.TextArea.Caret.PositionChanged += OnCaretChanged;
        editor.TextArea.SelectionChanged += OnCaretChanged;
        editor.TextArea.TextEntering += OnTextEntering;
        editor.TextArea.TextEntered += OnTextEntered;
        // Tunnel: with extra carets, Backspace/Delete/Enter must be seen before AvaloniaEdit handles them.
        editor.TextArea.AddHandler(InputElement.KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        editor.TextArea.AddHandler(InputElement.KeyUpEvent, OnKeyUp, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        editor.AddHandler(InputElement.PointerWheelChangedEvent, OnPointerWheel, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        view.PointerMoved += OnPointerMoved;
        view.PointerExited += OnPointerExited;
        view.PointerPressed += OnPointerPressed;
        _multiCaret.Changed += (_, _) => OnCaretChanged(this, EventArgs.Empty);

        view.AttachedToVisualTree += OnViewAttached;
        view.DetachedFromVisualTree += OnViewDetached;
        UpdateDiagnostics();
        UpdateGrammar();
        RefreshAll();
        Ui.Post(ShowExceptionHelperIfStopped);
        _attached = attach;
        if (attach)
        {
            dockable.Attach(this);
        }
    }

    public TextEditor Editor { get; }

    /// <summary>The test margin (tests and the headless UI test).</summary>
    public TestMargin TestMargin => _testMargin;

    /// <summary>The send glyphs of a .http file (M15a).</summary>
    public HttpRequestMargin HttpMargin => _httpMargin;

    /// <summary>The benchmark glyphs (M18b).</summary>
    public BenchmarkMargin BenchmarkMargin => _benchmarkMargin;

    /// <summary>The coverage coloring (tests and the headless UI test).</summary>
    public CoverageMargin CoverageMargin => _coverageMargin;

    /// <summary>The profiler's hot lines (M18; tests).</summary>
    public HotLineMargin HotLineMargin => _hotLineMargin;

    /// <summary>The Git changes of the gutter (the overview ruler).</summary>
    internal IReadOnlyList<Workbench.Git.LineChange> GitChanges => _gitMargin.Changes;

    /// <summary>The bookmark glyphs (tests).</summary>
    public BookmarkMargin BookmarkMargin => _bookmarkMargin;

    /// <summary>Inlay hints, CodeLens, the inheritance margin, guides and bracket colors (M12a).</summary>
    public EditorInsights Insights => _insights;

    /// <summary>AI inline suggestions (M28b).</summary>
    public InlineSuggestions InlineSuggestions => _inline;

    /// <summary>AI next-edit suggestions (M28b).</summary>
    public NextEditSuggestions NextEditSuggestions => _nextEdit;

    private Avalonia.Media.IBrush InlineSuggestionBrush() => ResourceBrush("Shell.Editor.InlayHint.Foreground");

    private Avalonia.Media.IBrush ResourceBrush(string key) =>
        Editor.TryFindResource(key, Editor.ActualThemeVariant, out var value) && value is Avalonia.Media.IBrush brush ? brush : Avalonia.Media.Brushes.Gray;

    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        // Right-clicking outside the selection moves the caret there first, as in other editors.
        if (e.TryGetPosition(Editor.TextArea.TextView, out var point)
            && Editor.TextArea.TextView.GetPosition(point + Editor.TextArea.TextView.ScrollOffset) is { } position)
        {
            var offset = Model.Text.GetOffset(position.Location);
            if (Editor.SelectionLength == 0 || offset < Editor.SelectionStart || offset > Editor.SelectionStart + Editor.SelectionLength)
            {
                Editor.TextArea.Caret.Offset = offset;
            }
        }

        _services.ShowEditorContextMenu(this, Editor.TextArea);
        e.Handled = true;
    }

    public CodeDocument Model => _dockable.Model;

    public SemanticColorizer Colorizer => _colorizer;

    public DiagnosticMarkers Markers => _markers;

    /// <summary>The Ctrl+hover link to a symbol's definition (tests).</summary>
    internal DefinitionLink Link => _link;

    public HighlightRenderer Highlights => _highlights;

    public FoldingManager Folding => _folding;

    public MultiCaretController MultiCaret => _multiCaret;

    /// <summary>Quick Find and Quick Replace; the view places it over the editor.</summary>
    public FindWidget Search => _search;

    public bool IsCompletionOpen => _completion is not null;

    internal CompletionPopup? CompletionWindow => _completion;

    internal SignatureHelpPopup? SignatureWindow => _signature;

    public bool IsSignatureHelpOpen => _signature is not null;

    public CaretInfo Caret
    {
        get
        {
            var caret = Editor.TextArea.Caret;
            return new CaretInfo(caret.Line, caret.Column, Editor.TextArea.Selection.Length, 1 + _multiCaret.ExtraCarets.Count);
        }
    }

    /// <summary>Raised when the caret or selection moves.</summary>
    public event EventHandler? CaretChanged;

    /// <summary>Raised when semantic tokens were applied (first highlight, benchmarks).</summary>
    public event EventHandler? TokensApplied;

    /// <summary>The colors of a C# file's syntax were shown before the service's full answer (benchmarks).</summary>
    public event EventHandler? SyntacticTokensApplied;

    /// <summary>The <c>resultId</c> of a token answer from the syntax alone (the C# service's, see docs/protocol.md).</summary>
    internal const string SyntacticResult = "syntactic";

    /// <summary>Whether the service's full tokens have been shown, and whether the syntax's were (tests, benchmarks).</summary>
    private bool _semanticShown;

    private bool SyntacticShown => _syntacticCount > 0;

    private int _syntacticCount;

    /// <summary>Whether a full answer of semantic tokens has been shown (benchmarks: not the syntax's first colors).</summary>
    internal bool SemanticTokensShown => _semanticShown;

    /// <summary>How many answers from the syntax alone were shown, each asked again for the full answer (tests).</summary>
    internal int SyntacticAnswers => _syntacticCount;

    private LanguageHostClient? Client => _services.Client(Model);

    /// <summary>The definitions of the symbol at an offset, for the Ctrl+hover link; null without a language service.</summary>
    private async Task<Codalus.LanguageServices.Protocol.Location[]?> DefinitionsAtAsync(int offset, CancellationToken cancellationToken) =>
        Client is { } client ? await client.DefinitionAsync(Model.Uri, Model.PositionAt(offset), cancellationToken).ConfigureAwait(true) : null;

    private CancellationTokenSource Restart(ref CancellationTokenSource? cts)
    {
        cts?.Cancel();
        cts?.Dispose();
        cts = new CancellationTokenSource();
        return cts;
    }

    // ------------------------------------------------------------------ options and theme

    private void OnOptionsChanged(object? sender, PropertyChangedEventArgs e) => ApplyOptions();

    /// <summary>The editor options of the document's language (its <c>"[languageId]"</c> settings over the general ones).</summary>
    private EditorOptions Options => _services.Options.For(Model.LanguageId);

    /// <summary>
    /// The glyph margins (breakpoints, bookmarks, run and test glyphs, the inheritance margin) left of the line numbers,
    /// the change bar, coverage and folding right of them, as in the classic IDE: AvaloniaEdit puts its line numbers (and the
    /// line after them) first whenever they're turned on.
    /// </summary>
    private void OrderMargins()
    {
        var margins = Editor.TextArea.LeftMargins;
        // The caret line's number in its own color (#83, D47): AvaloniaEdit's margin, replaced once each time numbers turn on.
        var numbers = (LineNumberMargin?)CurrentLineNumberMargin.Install(Editor, Avalonia.Controls.ResourceNodeExtensions.GetResourceObservable(Editor, "Shell.Editor.LineNumbers.Current"));
        if (numbers is null)
        {
            return;
        }

        var at = margins.IndexOf(numbers);
        var separator = at + 1 < margins.Count && margins[at + 1] is Avalonia.Controls.Shapes.Line line ? line : null;
        margins.Remove(numbers);
        if (separator is not null)
        {
            margins.Remove(separator);
        }

        var before = margins.IndexOf(_gitMargin);
        before = before < 0 ? margins.Count : before;
        margins.Insert(before, numbers);
        if (separator is not null)
        {
            margins.Insert(before + 1, separator);
        }
    }

    private void ApplyOptions()
    {
        var options = Options;
        var editorOptions = Editor.Options;
        editorOptions.IndentationSize = _documentOptions?.IndentSize ?? options.TabSize;
        editorOptions.ConvertTabsToSpaces = _documentOptions?.InsertSpaces ?? options.InsertSpaces;
        editorOptions.ShowSpaces = options.RenderWhitespace;
        editorOptions.ShowTabs = options.RenderWhitespace;
        editorOptions.HighlightCurrentLine = options.HighlightCurrentLine;
        editorOptions.ShowColumnRulers = options.Rulers.Count > 0;
        editorOptions.ColumnRulerPositions = [.. options.Rulers];
        editorOptions.EnableHyperlinks = false;
        editorOptions.EnableEmailHyperlinks = false;
        editorOptions.AllowScrollBelowDocument = true;
        Editor.WordWrap = options.WordWrap;
        Editor.ShowLineNumbers = options.LineNumbers;
        OrderMargins();
    }

    private void OnThemeChanged(object? sender, EventArgs e) => ApplyTheme();

    private TintColorizer? _grammar;

    /// <summary>The TextMate grammar scope coloring this document, or null (tests).</summary>
    public string? GrammarScope { get; private set; }

    /// <summary>The grammar colorizer of a grammar-colored document (tests).</summary>
    internal TintColorizer? Grammar => _grammar;

    /// <summary>The distinct text colors on a rendered line (smoke test, benchmarks).</summary>
    internal int LineColors(int line)
    {
        var view = Editor.TextArea.TextView;
        view.EnsureVisualLines();
        return view.GetVisualLine(line) is { } visual ? Colors(visual) : 0;
    }

    /// <summary>Whether the grammar has colored a visible line yet (benchmarks: the TextMate equivalent of <see cref="TokensApplied"/>).</summary>
    internal bool GrammarColored()
    {
        var view = Editor.TextArea.TextView;
        view.EnsureVisualLines();
        return GrammarScope is not null && view.VisualLinesValid && view.VisualLines.Any(l => Colors(l) >= 2);
    }

    private static int Colors(VisualLine line) =>
        line.Elements.Select(e => e.TextRunProperties.ForegroundBrush is Avalonia.Media.ISolidColorBrush brush ? brush.Color : default).Distinct().Count();

    /// <summary>Colors the document with its language's TextMate grammar (ADR 0016), if it has one.</summary>
    private void UpdateGrammar()
    {
        var scope = Model.IsLarge ? null : _services.TextMate.ScopeFor(Model.LanguageId);
        if (scope == GrammarScope)
        {
            return;
        }

        GrammarScope = scope;
        RemoveGrammar();
        if (scope is null)
        {
            return;
        }

        try
        {
            var grammar = new TintColorizer(
                Editor.TextArea.TextView, _services.TextMate, scope, _services.TextMate.ThemeFor(_services.Theme.Id), _services.Log);
            _grammar = grammar;
            Editor.TextArea.TextView.LineTransformers.Add(grammar);
            KeepSemanticColorsOverGrammar();
            _insights.KeepColorizerLast();
            KeepLongLinesLast();
            MatchGrammarToView(); // a tab not shown yet, or the language changed while hidden
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Log($"TextMate: {Model.Name}: {ex.Message}");
            RemoveGrammar();
            GrammarScope = null;
        }
    }

    private void RemoveGrammar()
    {
        if (_grammar is { } grammar)
        {
            _grammar = null;
            Editor.TextArea.TextView.LineTransformers.Remove(grammar);
            grammar.Dispose();
            Editor.TextArea.TextView.Redraw();
        }
    }

    /// <summary>
    /// Puts the semantic tokens (and the diagnostics' marks) after the grammar's colors, which are added last: where the
    /// language service classified the text (Razor's markup and C#), its colors win.
    /// </summary>
    private void KeepSemanticColorsOverGrammar()
    {
        var transformers = Editor.TextArea.TextView.LineTransformers;
        var grammar = transformers.OfType<TintColorizer>().FirstOrDefault();
        if (grammar is null || transformers.IndexOf(_colorizer) > transformers.IndexOf(grammar))
        {
            return;
        }

        transformers.Remove(_colorizer);
        transformers.Remove(_markers);
        transformers.Insert(transformers.IndexOf(grammar) + 1, _colorizer);
        transformers.Insert(transformers.IndexOf(_colorizer) + 1, _markers);
    }

    // ------------------------------------------------------------------ the grammar's tokenizer while hidden

    /// <summary>Whether the grammar's tokenizer may run now (tests: a hidden editor's doesn't).</summary>
    internal bool GrammarTokenizing => _grammar is { IsTokenizing: true };

    /// <summary>
    /// Whether the grammar has tokenized every visible line and they were drawn with its colors (benchmarks: unlike
    /// <see cref="GrammarColored"/>, also true of grammars that color whole lines one color, as diffs').
    /// </summary>
    internal bool GrammarVisibleColored()
    {
        var view = Editor.TextArea.TextView;
        view.EnsureVisualLines();
        if (GrammarScope is null || !view.VisualLinesValid || view.VisualLines.Count == 0 || _grammar is not { } grammar)
        {
            return false;
        }

        var last = view.VisualLines[^1].LastDocumentLine.LineNumber - 1;
        var plain = (Editor.Foreground as Avalonia.Media.ISolidColorBrush)?.Color;
        return grammar.IsLineTokenized(last)
            && view.VisualLines.Any(l => l.Elements.Any(e => e.TextRunProperties.ForegroundBrush is Avalonia.Media.ISolidColorBrush brush && brush.Color != plain));
    }

    /// <summary>Whether the grammar's tokenizer has tokenized the document's last line (benchmarks: the whole file is colored).</summary>
    internal bool GrammarComplete() =>
        _grammar is { } grammar && grammar.LineCount is var count and > 0 && grammar.IsLineTokenized(count - 1);

    /// <summary>The scopes the grammar's tokenizer has for a one-based line's column, null when it has none (tests).</summary>
    internal IReadOnlyList<string>? GrammarScopesAt(int line, int column) => _grammar?.ScopesAt(line - 1, column);

    /// <summary>The tokenizer's state and its first lines', for a test's failure: whether each is waiting to be tokenized, and its tokens.</summary>
    internal string DescribeGrammar() => _grammar?.Describe() ?? "no tokenizer";

    private bool _grammarCheckScheduled;

    private void OnViewAttached(object? sender, VisualTreeAttachmentEventArgs e) => ScheduleGrammarCheck();

    private void OnViewDetached(object? sender, VisualTreeAttachmentEventArgs e) => ScheduleGrammarCheck();

    /// <summary>
    /// Checks once things settle: Dock detaches a view and attaches it again in one go when it moves (a tab dragged to
    /// another pane or a floating window, Window > Split), and its tokenizer isn't stopped and started for that.
    /// </summary>
    private void ScheduleGrammarCheck()
    {
        if (_grammarCheckScheduled)
        {
            return;
        }

        _grammarCheckScheduled = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _grammarCheckScheduled = false;
                if (!_disposed)
                {
                    MatchGrammarToView();
                }
            },
            DispatcherPriority.Background);
    }

    /// <summary>
    /// Stops the grammar's tokenizer while the editor isn't shown (an inactive tab: Dock detaches its view), and starts
    /// it again when the editor shows: a session of many JSON, XML or Markdown tabs doesn't tokenize them all at once
    /// (M56). The lines' states stay: edits meanwhile mark their lines, and the tokenizer goes on from there.
    /// </summary>
    private void MatchGrammarToView()
    {
        if (_grammar is not { } grammar)
        {
            return;
        }

        if (TopLevel.GetTopLevel(Editor.TextArea.TextView) is null)
        {
            grammar.Pause();
        }
        else
        {
            grammar.Resume();
            Editor.TextArea.TextView.Redraw();
        }
    }

    /// <summary>The cut of long lines after every colorizer (a grammar's is added last): nothing draws past it.</summary>
    private void KeepLongLinesLast()
    {
        var transformers = Editor.TextArea.TextView.LineTransformers;
        if (transformers[^1] != _longLines)
        {
            transformers.Remove(_longLines);
            transformers.Add(_longLines);
        }
    }

    /// <summary>The cuts of long lines made so far, one each time such a line is built (tests).</summary>
    internal int LongLineCuts => _longLines.Cuts;

    private void ApplyTheme()
    {
        var theme = _services.Theme;
        _colorizer.Theme = theme;
        _markers.Theme = theme;
        _highlights.Theme = theme;
        Editor.TextArea.SelectionBrush = theme.Selection;
        Editor.TextArea.TextView.CurrentLineBackground = theme.CurrentLine;
        Editor.TextArea.TextView.CurrentLineBorder = new Avalonia.Media.Pen(Avalonia.Media.Brushes.Transparent, 0);
        _grammar?.SetTheme(_services.TextMate.ThemeFor(theme.Id));
        Editor.TextArea.TextView.Redraw();
    }

    // ------------------------------------------------------------------ document changes

    private void OnDocumentChanging(object? sender, DocumentChangeEventArgs e) => _colorizer.OnDocumentChanging(e, Model.Text);

    private void OnContentChanged(object? sender, CodeDocumentChangedEventArgs e)
    {
        ScheduleTokens(s_editDelay);
        ScheduleFolding(TimeSpan.FromMilliseconds(500));
        _highlights.Set(HighlightRenderer.Kind.Read, []);
        _highlights.Set(HighlightRenderer.Kind.Write, []);
        _coverageMargin.MarkEdited();
        if (_dockable.IsPreview)
        {
            _dockable.IsPreview = false; // editing keeps a preview tab open
        }
    }

    private void OnReloaded(object? sender, EventArgs e)
    {
        _insights.Reloaded();
        RefreshAll();
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodeDocument.LanguageId))
        {
            ApplyOptions();
            UpdateGrammar();
            RefreshAll();
            _httpMargin.Refresh();
        }
    }

    /// <summary>Requests everything again: after the language service (re)started, or the document was reloaded.</summary>
    public void RefreshAll()
    {
        // A symbol under the Ctrl+hover pointer that the service didn't know may be known now.
        _link.Recheck();

        // Highlighting the visible lines first; folding (a walk of the whole file), options and the insights (CodeLens,
        // inlay hints and document symbols, whose answers for a 100k-line file are megabytes the service computes beside
        // the first classification) when it's done.
        _refreshPending = true;
        if (_tokensInFlight is { } request && request.Version == Model.Version && ReferenceEquals(request.Client, Client))
        {
            // The same service is answering for this text (it finished loading projects meanwhile): its answer shows
            // first and is asked for again after. Cancelling would throw away the work of the first classification of
            // a large file, the slowest request of an open (file_highlight_ms).
            _tokensAgain = true;
        }
        else
        {
            ScheduleTokens(TimeSpan.Zero);
        }
    }

    private bool _refreshPending;

    /// <summary>A refresh asked for while the editor was hidden, done when it shows again.</summary>
    private bool _refreshWhenShown;

    /// <summary>Whether the editor would ask again for everything the next time it shows (tests).</summary>
    internal bool RefreshesWhenShown => _refreshWhenShown;

    /// <summary>Requests everything again now if the editor shows, else the next time it does (its visual lines are built again).</summary>
    public void RefreshWhenShown()
    {
        if (IsShown)
        {
            _refreshWhenShown = false;
            RefreshAll();
        }
        else
        {
            _refreshWhenShown = true;
        }
    }

    private void AfterTokens()
    {
        if (_refreshPending)
        {
            _refreshPending = false;
            _insights.Refresh();
            ScheduleFolding(TimeSpan.Zero);
            _ = LoadDocumentOptionsAsync();
        }
    }

    private async Task LoadDocumentOptionsAsync()
    {
        // codalus/documentOptions is our hosts' extension; FsAutoComplete and the web servers don't have it.
        if (Client is not { } client || Model.LanguageId == ShellHost.FSharpLanguageId || ShellHost.IsWebLanguage(Model.LanguageId ?? string.Empty))
        {
            return;
        }

        try
        {
            _documentOptions = await client.DocumentOptionsAsync(Model.Uri, CancellationToken.None).ConfigureAwait(true);
            if (!_disposed)
            {
                ApplyOptions();
            }
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            Report(ex);
        }
    }

    /// <summary>Failed language requests go to the Language Services log (cancellations are expected and dropped).</summary>
    private void Report(Exception ex)
    {
        if (ex is not OperationCanceledException)
        {
            _services.Log($"{Model.Name}: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static bool IsTransient(Exception ex) =>
        ex is OperationCanceledException or JsonRpcConnectionLostException or JsonRpcRemoteException or InvalidOperationException;

    // ------------------------------------------------------------------ semantic highlighting

    private void OnViewChanged(object? sender, EventArgs e)
    {
        if (_refreshWhenShown && IsShown)
        {
            _refreshWhenShown = false;
            RefreshAll();
        }

        if (_gitMarkersWhenShown && IsShown)
        {
            // Shown again: the change markers asked for meanwhile, once (after this layout pass, by the timer).
            _gitMarkersWhenShown = false;
            _gitTimer.Stop();
            _gitTimer.Start();
        }

        LightbulbChanged?.Invoke(this, EventArgs.Empty);
        var visible = VisibleLines();
        if (!_colorizer.Covers(visible) && !TokensInFlightCover(visible))
        {
            ScheduleTokens(s_scrollDelay);
        }
    }

    /// <summary>
    /// True if the request in flight asks for every line of the range for the current text. Every redraw rebuilds the
    /// visual lines (CodeLens, inlay hints, Git lenses arriving), and a redraw used to restart the request while the
    /// service was still classifying, so a large file's first colors waited for the last redraw of the open.
    /// </summary>
    private bool TokensInFlightCover((int First, int Last) range) =>
        _tokensInFlight is { } request && request.Version == Model.Version && range.First >= request.Start && range.Last <= request.End;

    /// <summary>Semantic tokens requests sent to the language service (tests: redraws while one is answered add none).</summary>
    internal int TokenRequests { get; private set; }

    private void ScheduleTokens(TimeSpan delay)
    {
        _tokensAgain = false;
        _ = TokensAsync(delay, Restart(ref _tokensCts).Token);
    }

    private async Task TokensAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        TokensRequest? request = null;
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(true);
            }

            if (Client is not { } client)
            {
                AfterTokens(); // no semantic tokens: folding and options still need their turn
                return;
            }

            if (client.Capabilities?.SemanticTokensProvider is not { } provider)
            {
                AfterTokens(); // a server without semantic tokens (the TextMate grammar colors the file)
                return;
            }

            var version = Model.Version;
            var (first, last) = VisibleLines();
            var start = Math.Max(0, first - TokenMarginLines);
            var end = Math.Min(Model.Text.LineCount, last + TokenMarginLines);
            if (!provider.Range)
            {
                (start, end) = (0, Model.Text.LineCount);
            }

            var range = new LanguageServices.Protocol.Range(new Position(start, 0), new Position(end, 0));
            TokenRequests++;
            _tokensInFlight = request = new TokensRequest(client, version, start, end);
            var tokens = await client.SemanticTokensAsync(Model.Uri, provider.Range ? range : null, cancellationToken).ConfigureAwait(true);
            if (cancellationToken.IsCancellationRequested || version != Model.Version || _disposed)
            {
                return; // stale: a newer edit is on its way
            }

            if (tokens.ResultId == SyntacticResult)
            {
                // The syntax's colors while the service compiles the project (keywords, literals, comments): shown
                // where no full answer is, never over one, and asked again at once for the full answer, which the
                // service then waits for. The insights wait for it too.
                if (!_semanticShown)
                {
                    _colorizer.Apply(start, end, SemanticColorizer.Remap(tokens.Data, provider.Legend.TokenTypes));
                    Editor.TextArea.TextView.Redraw();
                    _syntacticCount++;
                    SyntacticTokensApplied?.Invoke(this, EventArgs.Empty);
                }

                _tokensAgain = true;
                return;
            }

            if (tokens.Data.Length == 0 && SyntacticShown && !_semanticShown)
            {
                // Still loading its projects: the syntax's colors stay until the service is ready (RefreshAll).
                AfterTokens();
                return;
            }

            _colorizer.Apply(start, end, SemanticColorizer.Remap(tokens.Data, provider.Legend.TokenTypes));
            _semanticShown = true;
            Editor.TextArea.TextView.Redraw();
            TokensApplied?.Invoke(this, EventArgs.Empty);
            AfterTokens();
        }
        catch (Exception ex) when (IsTransient(ex) && ex is not OperationCanceledException)
        {
            AfterTokens();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (request is not null && ReferenceEquals(_tokensInFlight, request))
            {
                _tokensInFlight = null;
                if (_tokensAgain && !_disposed)
                {
                    ScheduleTokens(TimeSpan.Zero); // RefreshAll came while this one was answered
                }
            }
        }
    }

    /// <summary>
    /// Keeps the semantic tokens of the lines sticky scroll pins (one-based <paramref name="lines"/>), and asks for the
    /// ones it lacks, a line at a time: a header far above the viewport is outside the window of tokens kept around it.
    /// </summary>
    public void KeepTokens(IReadOnlyList<int> lines)
    {
        var zeroBased = lines.Select(l => l - 1).ToList();
        _colorizer.Pin(zeroBased);
        if (_pinnedTokens.Version != Model.Version)
        {
            _pinnedTokens = (Model.Version, []);
        }

        var missing = zeroBased.Where(l => !_colorizer.Knows(l) && _pinnedTokens.Requested.Add(l)).ToList();
        if (missing.Count > 0)
        {
            _ = PinnedTokensAsync(missing);
        }
    }

    private async Task PinnedTokensAsync(List<int> lines)
    {
        try
        {
            // A server without range requests sends the whole document's tokens, which cover every line.
            if (Client is not { Capabilities.SemanticTokensProvider: { Range: true } provider } client)
            {
                return;
            }

            var version = Model.Version;
            foreach (var line in lines)
            {
                var range = new LanguageServices.Protocol.Range(new Position(line, 0), new Position(line + 1, 0));
                var tokens = await client.SemanticTokensAsync(Model.Uri, range, CancellationToken.None).ConfigureAwait(true);
                if (version != Model.Version || _disposed)
                {
                    return;
                }

                if (tokens.ResultId == SyntacticResult)
                {
                    // Asked again with the full answer (the service waits for it now).
                    tokens = await client.SemanticTokensAsync(Model.Uri, range, CancellationToken.None).ConfigureAwait(true);
                    if (version != Model.Version || _disposed)
                    {
                        return;
                    }
                }

                _colorizer.ApplyLine(line, SemanticColorizer.Remap(tokens.Data, provider.Legend.TokenTypes));
            }

            Editor.TextArea.TextView.Redraw();
        }
        catch (Exception ex) when (IsTransient(ex))
        {
        }
    }

    /// <summary>Zero-based, end-exclusive range of visible lines.</summary>
    public (int First, int Last) VisibleLines()
    {
        var view = Editor.TextArea.TextView;
        if (!view.VisualLinesValid || view.VisualLines.Count == 0)
        {
            return (0, Math.Min(Model.Text.LineCount, 100));
        }

        return (view.VisualLines[0].FirstDocumentLine.LineNumber - 1, view.VisualLines[^1].LastDocumentLine.LineNumber);
    }

    // ------------------------------------------------------------------ folding

    private void ScheduleFolding(TimeSpan delay)
    {
        if (!Model.IsLarge && !_inDiff)
        {
            FoldingPasses++;
            _ = FoldingAsync(delay, Restart(ref _foldingCts).Token);
        }
    }

    /// <summary>The folding passes started so far (tests: none for a large file).</summary>
    internal int FoldingPasses { get; private set; }

    private async Task FoldingAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(true);
            }

            if (Client is not { Capabilities.FoldingRangeProvider: true } client)
            {
                // No language server folding: XML elements, markers and indentation (ADR 0016).
                var version0 = Model.Version;
                var snapshot = Model.Text.CreateSnapshot();
                var configuration = Configuration;
                var languageId = Model.LanguageId;
                var folded = Folded();
                var local = await Task.Run(
                    () => LanguageFeatures.CapFoldings(LanguageFeatures.Foldings(new AvaloniaEdit.Document.TextDocument(snapshot), languageId, configuration), folded),
                    cancellationToken).ConfigureAwait(true);
                if (!cancellationToken.IsCancellationRequested && version0 == Model.Version && !_disposed)
                {
                    _folding.UpdateFoldings(local, -1);
                    foreach (var section in _folding.AllFoldings)
                    {
                        section.Tag = null; // no kinds: Collapse to Definitions folds everything
                    }
                }

                return;
            }

            var version = Model.Version;
            var ranges = await client.FoldingRangesAsync(Model.Uri, cancellationToken).ConfigureAwait(true);
            if (cancellationToken.IsCancellationRequested || version != Model.Version || _disposed)
            {
                return;
            }

            ApplyFoldings(ranges);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            Report(ex);
        }
    }

    public void ApplyFoldings(IReadOnlyList<FoldingRange> ranges)
    {
        var document = Model.Text;
        var foldings = new List<NewFolding>();
        var kinds = new Dictionary<(int Start, int End), string>();
        foreach (var range in ranges)
        {
            if (range.StartLine + 1 > document.LineCount || range.EndLine + 1 > document.LineCount || range.EndLine <= range.StartLine)
            {
                continue;
            }

            var startLine = document.GetLineByNumber(range.StartLine + 1);
            var endLine = document.GetLineByNumber(range.EndLine + 1);
            var start = Math.Min(startLine.EndOffset, startLine.Offset + (range.StartCharacter ?? startLine.Length));
            if (range.Kind is FoldingKinds.Comment or FoldingKinds.Imports or FoldingKinds.Region)
            {
                start = startLine.Offset + (startLine.Length - document.GetText(startLine.Offset, startLine.Length).TrimStart().Length); // fold the whole first line
            }

            foldings.Add(new NewFolding(start, endLine.EndOffset) { Name = range.CollapsedText ?? "…" });
            if (range.Kind is { } kind)
            {
                kinds.TryAdd((start, endLine.EndOffset), kind);
            }
        }

        foldings.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
        _folding.UpdateFoldings(LanguageFeatures.CapFoldings(foldings, Folded()), -1);

        // Each section keeps its range's kind (sections move with edits; a kept section takes its new range's kind).
        foreach (var section in _folding.AllFoldings)
        {
            section.Tag = kinds.GetValueOrDefault((section.StartOffset, section.EndOffset));
        }
    }

    /// <summary>Where the collapsed foldings are: kept when the foldings are capped.</summary>
    private HashSet<(int Start, int End)> Folded() => [.. _folding.AllFoldings.Where(f => f.IsFolded).Select(f => (f.StartOffset, f.EndOffset))];

    /// <summary>Toggles the innermost folding at the caret (Ctrl+M Ctrl+M).</summary>
    public void ToggleFoldAtCaret()
    {
        var offset = Editor.CaretOffset;
        var line = Model.Text.GetLineByOffset(offset);
        var folding = _folding.GetFoldingsContaining(offset).LastOrDefault()
                      ?? _folding.GetFoldingsAt(line.Offset).FirstOrDefault()
                      ?? _folding.AllFoldings.FirstOrDefault(f => f.StartOffset >= line.Offset && f.StartOffset <= line.EndOffset);
        if (folding is not null)
        {
            folding.IsFolded = !folding.IsFolded;
        }
    }

    /// <summary>Collapses (true) or expands (false) every folding; Expand All Outlining (Ctrl+M Ctrl+X) expands.</summary>
    public void SetAllFolded(bool folded)
    {
        foreach (var folding in _folding.AllFoldings)
        {
            folding.IsFolded = folded;
        }
    }

    /// <summary>
    /// Toggle All Outlining (Ctrl+M Ctrl+L), as the classic IDE does: expands every folding when any is collapsed, and
    /// collapses them all when none is.
    /// </summary>
    public void ToggleAllFolded() => SetAllFolded(!_folding.AllFoldings.Any(f => f.IsFolded));

    /// <summary>
    /// Collapse to Definitions (Ctrl+M Ctrl+O), as the classic IDE does: when the language server marks members
    /// (<see cref="FoldingKinds.Member"/>, the C# and Visual Basic hosts), it collapses members, <c>using</c> groups and
    /// comments, and expands the namespaces, types and regions that hold them, so the definitions show. Without members
    /// (another server, or folding by indentation) it collapses every folding.
    /// </summary>
    public void CollapseToDefinitions()
    {
        var all = _folding.AllFoldings.ToList();
        if (!all.Any(f => f.Tag is FoldingKinds.Member))
        {
            SetAllFolded(true);
            return;
        }

        // AllFoldings is sorted by start; the foldings nest, so the first definition starting inside a folding ends inside it.
        var definitions = all.Where(IsDefinition).Select(f => f.StartOffset).ToList();
        foreach (var folding in all)
        {
            if (IsDefinition(folding))
            {
                folding.IsFolded = true;
                continue;
            }

            var next = definitions.BinarySearch(folding.StartOffset);
            next = next < 0 ? ~next : next;
            if (next < definitions.Count && definitions[next] < folding.EndOffset)
            {
                folding.IsFolded = false;
            }
        }

        static bool IsDefinition(FoldingSection folding) => folding.Tag is FoldingKinds.Member or FoldingKinds.Imports or FoldingKinds.Comment;
    }

    // ------------------------------------------------------------------ diagnostics

    private void OnDiagnosticsChanged(object? sender, string path)
    {
        if (SolutionPaths.Comparer.Equals(path, Model.Path))
        {
            Ui.Post(UpdateDiagnostics);
        }
    }

    private void UpdateDiagnostics()
    {
        if (_disposed)
        {
            return;
        }

        var diagnostics = _services.Diagnostics.For(Model.Path);
        _markers.Set(diagnostics, Model.OffsetAt);
        _insights.UpdateDiagnostics(diagnostics);
        Editor.TextArea.TextView.Redraw();
        LightbulbChanged?.Invoke(this, EventArgs.Empty);
    }

    // ------------------------------------------------------------------ caret: brackets, references, signature help

    private void OnCaretChanged(object? sender, EventArgs e)
    {
        CaretChanged?.Invoke(this, EventArgs.Empty);
        LightbulbChanged?.Invoke(this, EventArgs.Empty);
        var brackets = HighlightRenderer.MatchBracket(Model.Text, Editor.CaretOffset);
        _highlights.Set(HighlightRenderer.Kind.Bracket, brackets is { } b ? [(b.Open, b.Open + 1), (b.Close, b.Close + 1)] : []);
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
        _ = DocumentHighlightsAsync(Restart(ref _highlightCts).Token);
        if (_signature is not null)
        {
            _ = SignatureHelpAsync(null, retrigger: true);
        }
    }

    private async Task DocumentHighlightsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(s_caretDelay, cancellationToken).ConfigureAwait(true);
            if (Client is not { } client || Editor.TextArea.Selection.Length > 0)
            {
                return;
            }

            var version = Model.Version;
            var highlights = await client.DocumentHighlightsAsync(Model.Uri, Model.PositionAt(Editor.CaretOffset), cancellationToken).ConfigureAwait(true);
            if (cancellationToken.IsCancellationRequested || version != Model.Version || _disposed)
            {
                return;
            }

            (int, int) Span(DocumentHighlight h) => (Model.OffsetAt(h.Range.Start), Model.OffsetAt(h.Range.End));
            _highlights.Set(HighlightRenderer.Kind.Read, highlights.Where(h => h.Kind != DocumentHighlightKind.Write).Select(Span));
            _highlights.Set(HighlightRenderer.Kind.Write, highlights.Where(h => h.Kind == DocumentHighlightKind.Write).Select(Span));
            Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            Report(ex);
        }
    }

    // ------------------------------------------------------------------ typing: completion and signature help

    private void OnTextEntering(object? sender, TextInputEventArgs e)
    {
        // Typing over a selection or with extra carets is handled by the multi-caret controller first.
        if (_multiCaret.ExtraCarets.Count > 0 && e.Text is { Length: > 0 } text && !e.Handled)
        {
            _multiCaret.Type(text);
            e.Handled = true;
            return;
        }

        // A commit character ("(", ".", ";", Space…) commits the completion list's selected item, then is typed.
        if (_completion is { } completion && e.Text is { Length: 1 } committing && !e.Handled && Editor.SelectionLength == 0
            && (committing[0] != ' ' || Options.CommitOnSpace) && completion.CommitsOn(committing[0]))
        {
            completion.CommitWith(committing[0]);
            if (_lateResolve is { ByCharacter: true } late)
            {
                late.Input = e; // done once this input's character is typed
            }

            return;
        }

        // Typing the closing character of an auto-closed pair moves over it.
        if (e.Text is { Length: 1 } typed && Options.AutoClosingBrackets && Editor.SelectionLength == 0
            && Editor.CaretOffset < Model.Text.TextLength && Model.Text.GetCharAt(Editor.CaretOffset) == typed[0]
            && Configuration?.AutoClosingPairs.Any(p => p.Close == typed && (p.Open != p.Close || _autoClosed?.Offset == Editor.CaretOffset)) == true)
        {
            Editor.CaretOffset++;
            _autoClosed = null;
            e.Handled = true;
        }
    }

    /// <summary>The last auto-inserted closing quote (typing it moves over it), following edits.</summary>
    private AvaloniaEdit.Document.TextAnchor? _autoClosed;

    /// <summary>The document's language configuration (comments, brackets, folding markers).</summary>
    public Workbench.Languages.LanguageConfiguration? Configuration => _services.TextMate.ConfigurationFor(Model.LanguageId);

    /// <summary>After an opening character of an auto-closing pair, inserts its closing one (VS Code's "languageDefined").</summary>
    private void AutoClose(string text)
    {
        if (!Options.AutoClosingBrackets || _multiCaret.ExtraCarets.Count > 0 || Configuration is not { } configuration
            || configuration.AutoClosingPairs.FirstOrDefault(p => p.Open.Length == 1 && p.Open == text) is not { } pair)
        {
            return;
        }

        var caret = Editor.CaretOffset;
        var document = Model.Text;
        var next = caret < document.TextLength ? document.GetCharAt(caret) : '\n';
        if (!(char.IsWhiteSpace(next) || ")]};,>".Contains(next, StringComparison.Ordinal)))
        {
            return; // only before whitespace, the end of the line or a closing character
        }

        if (pair.Open == pair.Close)
        {
            // Quotes: not after a word character (it's an apostrophe), not inside a string or comment.
            var previous = caret >= 2 ? document.GetCharAt(caret - 2) : ' ';
            var line = document.GetLineByOffset(caret);
            var before = document.GetText(line.Offset, caret - 1 - line.Offset);
            if (char.IsLetterOrDigit(previous) || before.Count(c => c == pair.Open[0]) % 2 == 1)
            {
                return;
            }
        }

        if (pair.NotIn.Contains("comment") && configuration.LineComment is { Length: > 0 } comment)
        {
            var line = document.GetLineByOffset(caret);
            if (document.GetText(line.Offset, caret - line.Offset).Contains(comment, StringComparison.Ordinal))
            {
                return;
            }
        }

        document.Insert(caret, pair.Close);
        Editor.CaretOffset = caret;
        _autoClosed = document.CreateAnchor(caret);
    }

    /// <summary>
    /// Enter between a pair of the language's brackets (<c>{|}</c>) puts the closing one on a line of its own, below an
    /// indented line for the caret, as VS Code and the classic IDE. Where the opening one goes is the language server's
    /// on-type formatting of Enter, which follows (C#'s <c>csharp_new_line_before_open_brace</c>).
    /// </summary>
    private void IndentBetweenBrackets()
    {
        if (_multiCaret.ExtraCarets.Count > 0 || Editor.SelectionLength > 0 || Model.IsReadOnly || Configuration is not { Brackets.Count: > 0 } configuration)
        {
            return;
        }

        var document = Model.Text;
        var caret = Editor.CaretOffset;
        var line = document.GetLineByOffset(caret);
        if (line.PreviousLine is not { } previous || !string.IsNullOrWhiteSpace(document.GetText(line.Offset, caret - line.Offset)))
        {
            return;
        }

        var opening = document.GetText(previous).TrimEnd();
        var after = document.GetText(caret, line.EndOffset - caret);
        if (!configuration.Brackets.Any(b => b.Open.Length > 0 && opening.EndsWith(b.Open, StringComparison.Ordinal) && after.StartsWith(b.Close, StringComparison.Ordinal)))
        {
            return;
        }

        var indentation = opening[..(opening.Length - opening.TrimStart().Length)];
        var inner = indentation + Editor.Options.IndentationString;
        var newLine = document.GetText(previous.EndOffset, previous.DelimiterLength);
        document.Replace(line.Offset, caret - line.Offset, inner + newLine + indentation);
        Editor.CaretOffset = line.Offset + inner.Length;
    }

    /// <summary>Comments or uncomments the selected lines (or the caret's line) with the language's comment syntax.</summary>
    public void Comment(CommentAction action)
    {
        if (Model.IsReadOnly)
        {
            return;
        }

        var document = Model.Text;
        var start = document.GetLineByOffset(Editor.SelectionStart).LineNumber;
        var endOffset = Editor.SelectionStart + Editor.SelectionLength;
        var end = document.GetLineByOffset(endOffset).LineNumber;
        if (Editor.SelectionLength > 0 && end > start && document.GetLineByNumber(end).Offset == endOffset)
        {
            end--; // a selection ending at the start of a line doesn't include it
        }

        if (!LanguageFeatures.CommentLines(document, start, end, Configuration, action))
        {
            _services.ShowMessage(Localizer.Get("msg.codeEditor.noComments", "This language has no comments."));
        }
    }

    private string WordBeforeCaret()
    {
        var caret = Editor.CaretOffset;
        var start = caret;
        while (start > 0 && (char.IsLetterOrDigit(Model.Text.GetCharAt(start - 1)) || Model.Text.GetCharAt(start - 1) is '_' or '-'))
        {
            start--;
        }

        return Model.Text.GetText(start, caret - start);
    }

    /// <summary>
    /// Word completion from the document, for languages without a language server's completion. The words are
    /// counted off the UI thread (<see cref="WordIndex"/>, refreshed at most every two seconds while typing) and
    /// completed with the words of the caret's line, so typing in large files stays within budget.
    /// </summary>
    public void CompleteWords() => _ = CompleteWordsAsync(Restart(ref _wordsCts).Token);

    private static readonly TimeSpan WordIndexRefresh = TimeSpan.FromSeconds(2);
    private CancellationTokenSource? _wordsCts;
    private volatile WordIndex? _wordIndex;
    private volatile Task<WordIndex>? _wordIndexTask;
    private long _wordIndexBuilt;

    private async Task CompleteWordsAsync(CancellationToken cancellationToken)
    {
        var caret = Editor.CaretOffset;
        var document = Model.Text;
        var start = caret;
        while (start > 0 && (char.IsLetterOrDigit(document.GetCharAt(start - 1)) || document.GetCharAt(start - 1) is '_' or '-'))
        {
            start--;
        }

        var prefix = document.GetText(start, caret - start);
        if (prefix.Length == 0)
        {
            return;
        }

        var version = Model.Version;
        var index = _wordIndex;
        if (index is null || (index.Version != version && _wordIndexTask is null && System.Diagnostics.Stopwatch.GetElapsedTime(_wordIndexBuilt) > WordIndexRefresh))
        {
            // Rebuilt in the background; until then the stale index plus the current line answer.
            var snapshot = document.CreateSnapshot();
            var build = _wordIndexTask = Task.Run(() => WordIndex.Build(snapshot, version, CancellationToken.None), CancellationToken.None);
            _ = build.ContinueWith(t =>
            {
                if (t.IsCompletedSuccessfully)
                {
                    _wordIndex = t.Result;
                }

                _wordIndexBuilt = System.Diagnostics.Stopwatch.GetTimestamp();
                _wordIndexTask = null;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            index ??= await build.ConfigureAwait(true);
        }

        var line = document.GetLineByOffset(caret);
        var words = index.Complete(prefix, document.GetText(line.Offset, line.Length).Remove(start - line.Offset, caret - start));
        if (words.Count == 0 || _completion is not null || _disposed || cancellationToken.IsCancellationRequested
            || Model.Version != version || Editor.CaretOffset != caret)
        {
            return;
        }

        var window = NewCompletionPopup(start, caret);
        foreach (var word in words)
        {
            window.CompletionList.CompletionData.Add(new CompletionData(
                new LanguageServices.Protocol.CompletionItem(word) { Kind = LanguageServices.Protocol.CompletionItemKind.Text },
                Task.FromResult,
                (data, segment) => document.Replace(segment.Offset, segment.Length, data.Item.Label)));
        }

        OpenCompletion(window);
        window.CompletionList.SelectItem(prefix);
    }

    private void OnTextEntered(object? sender, TextInputEventArgs e)
    {
        if (e.Text is "\n" or "\r\n" or "\r")
        {
            IndentBetweenBrackets();
        }

        if (e.Text is { Length: 1 } entered)
        {
            AutoClose(entered);
            if (_lateResolve is { ByCharacter: true, Version: null } late)
            {
                if (late.Input == e)
                {
                    late.Version = Model.Version; // the character that committed the item is typed (and its pair closed)
                    TryApplyLateResolve(late);
                }
                else
                {
                    _lateResolve = null; // that character wasn't typed (another handler took it): the commit's offsets are stale
                }
            }

            if (entered == "/" && AtDocCommentStart())
            {
                _ = DocCommentAsync();
                return;
            }
        }

        if (e.Text is { Length: > 0 } wordStart && Client?.Capabilities?.CompletionProvider is null && _completion is null
            && (char.IsLetter(wordStart[^1]) || wordStart[^1] == '_') && Model.LanguageId is not (null or "plaintext"))
        {
            // No language server completion: offer the document's words once a word is three letters long.
            var caret = Editor.CaretOffset;
            if (caret >= 3 && char.IsLetter(Model.Text.GetCharAt(caret - 2)) && char.IsLetter(Model.Text.GetCharAt(caret - 3))
                && (caret == 3 || !char.IsLetterOrDigit(Model.Text.GetCharAt(caret - 4))))
            {
                CompleteWords();
            }
        }

        // Enter is "\n" whatever the document's line ends (on-type formatting's trigger, M35).
        var typed = e.Text == "\r\n" ? "\n" : e.Text;
        if (typed is not { Length: 1 } text || Client is not { Capabilities: { } capabilities })
        {
            return;
        }

        var c = text[0];
        if (capabilities.SignatureHelpProvider is { } signature)
        {
            if (signature.TriggerCharacters.Contains(text))
            {
                _ = SignatureHelpAsync(text, retrigger: _signature is not null);
            }
            else if (signature.RetriggerCharacters.Contains(text) && _signature is not null)
            {
                _ = SignatureHelpAsync(text, retrigger: true);
            }
        }

        if (Options.FormatOnType && !Model.IsReadOnly && _multiCaret.ExtraCarets.Count == 0
            && capabilities.DocumentOnTypeFormattingProvider is { } onType
            && (onType.FirstTriggerCharacter == text || onType.MoreTriggerCharacter?.Contains(text) == true))
        {
            _ = FormatOnTypeAsync(text);
        }

        if (capabilities.CompletionProvider is { } completion)
        {
            var isTrigger = completion.TriggerCharacters.Contains(text) || (Model.LanguageId == ShellHost.RazorLanguageId && text is "<" or "\"" or "/" or "=")
                || (Model.LanguageId is ShellHost.AxamlLanguageId or ShellHost.XamlLanguageId && text is "{" or "/" or "=" or "|");
            if (_completion is null && isTrigger)
            {
                ShowCompletion(text);
            }
            else if (_completion is null && (char.IsLetter(c) || c == '_') && !IsWordCharacterAt(Editor.CaretOffset))
            {
                // Only a letter that starts a word asks (Roslyn's rule, as the classic IDE): one typed right before a
                // word ("v" before "InitializeComponent") is an edit of that word, not the start of a new one.
                // A server that had nothing complete for this word isn't asked again while it grows (as VS Code).
                if (WordStart(Editor.CaretOffset) != _noCompletionWordStart || Model.Version != _noCompletionVersion + 1)
                {
                    ShowCompletion();
                }
                else
                {
                    _noCompletionVersion = Model.Version;
                    if (WordBeforeCaret().Length >= 3)
                    {
                        CompleteWords();
                    }
                }
            }
            else if (_completion is not null && c == '.')
            {
                _completion.Close();
                ShowCompletion(text);
            }
        }
    }

    /// <summary>The on-type format asked for and not answered yet: its character and the document version it's for.</summary>
    private (string Character, int Version)? _formatOnType;

    private async Task FormatOnTypeAsync(string ch)
    {
        try
        {
            if (Client is not { } client)
            {
                return;
            }

            var version = Model.Version;
            var options = new FormattingOptions(Editor.Options.IndentationSize, Editor.Options.ConvertTabsToSpaces);
            _formatOnType = (ch, version);
            var edits = await client.FormatOnTypeAsync(Model.Uri, Model.PositionAt(Editor.CaretOffset), ch, options, CancellationToken.None).ConfigureAwait(true);
            if (_formatOnType == (ch, version))
            {
                _formatOnType = null;
            }

            if (edits.Length > 0 && version == Model.Version && !_disposed && _completion is null)
            {
                // Text the server adds at the caret (an XML end tag, M35) goes after it: the caret stays where the user typed.
                var caret = Model.Text.CreateAnchor(Editor.CaretOffset);
                caret.MovementType = AvaloniaEdit.Document.AnchorMovementType.BeforeInsertion;
                Model.ApplyEdits(edits);
                if (!caret.IsDeleted)
                {
                    Editor.CaretOffset = caret.Offset;
                }
            }
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            Report(ex);
        }
    }

    /// <summary>The line (1-based) where the lightbulb shows: the caret's, when it has a diagnostic; else null.</summary>
    public int? LightbulbLine
    {
        get
        {
            var line = Model.Text.GetLineByOffset(Editor.CaretOffset);
            return _markers.AnyOn(line.Offset, line.Length) ? line.LineNumber : null;
        }
    }

    /// <summary>The lightbulb may have moved (caret, diagnostics, scrolling).</summary>
    public event EventHandler? LightbulbChanged;

    /// <summary>Opens completion at the caret (Ctrl+Space, or a typed trigger character).</summary>
    private int _noCompletionWordStart = -1;
    private int _noCompletionVersion;

    /// <summary>The start of the identifier that ends at <paramref name="offset"/>.</summary>
    private int WordStart(int offset)
    {
        var document = Model.Text;
        while (offset > 0 && (char.IsLetterOrDigit(document.GetCharAt(offset - 1)) || document.GetCharAt(offset - 1) == '_'))
        {
            offset--;
        }

        return offset;
    }

    public void ShowCompletion(string? triggerCharacter = null) => _ = CompletionAsync(triggerCharacter, Restart(ref _completionCts).Token);

    private async Task CompletionAsync(string? triggerCharacter, CancellationToken cancellationToken)
    {
        try
        {
            if (Client is not { } client || Model.IsReadOnly)
            {
                _services.Log($"{Model.Name}: completion not requested ({(Model.IsReadOnly ? "read-only" : "no language service client yet")})");
                return;
            }

            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            var requestedAt = Editor.CaretOffset;
            var context = triggerCharacter is null
                ? new CompletionContext(CompletionTriggerKind.Invoked, null)
                : new CompletionContext(CompletionTriggerKind.TriggerCharacter, triggerCharacter);
            var position = Model.PositionAt(requestedAt);
            var request = client.CompletionAsync(Model.Uri, position, context, cancellationToken);
            var (embedded, embeddedList) = await EmbeddedCompletionAsync(requestedAt, position, context, cancellationToken).ConfigureAwait(true);
            var list = await request.ConfigureAwait(true);
            var embeddedItems = new HashSet<LanguageServices.Protocol.CompletionItem>(ReferenceEqualityComparer.Instance);
            if (embeddedList is { Items.Length: > 0 })
            {
                // HTML in Razor (ADR 0027): the HTML server's elements and attributes replace the same names from the C# host.
                var labels = embeddedList.Items.Select(i => i.Label).ToHashSet(StringComparer.Ordinal);
                embeddedItems.UnionWith(embeddedList.Items);
                list = list with { IsIncomplete = list.IsIncomplete || embeddedList.IsIncomplete, Items = [.. list.Items.Where(i => !labels.Contains(i.Label)), .. embeddedList.Items] };
            }

            if (_services.ExtraCompletions(Model, requestedAt) is { Count: > 0 } extra)
            {
                var labels = extra.Select(i => i.Label).ToHashSet(StringComparer.Ordinal);
                list = list with { Items = [.. list.Items.Where(i => !labels.Contains(i.Label)), .. extra] };
            }
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) is { TotalSeconds: > 2 } slow)
            {
                _services.Log($"{Model.Name}: completion took {slow.TotalSeconds:0.0} s");
            }

            // Snippets whose prefix starts with the typed word count too: they show even when the server has nothing.
            var typed = WordBeforeCaret();
            var snippets = SnippetItems(triggerCharacter).Where(s => typed.Length == 0 || s.Label.StartsWith(typed, StringComparison.OrdinalIgnoreCase)).ToList();
            if (list.Items.Length == 0 && snippets.Count == 0 && !list.IsIncomplete && triggerCharacter is null && Model.LanguageId != ShellHost.CSharpLanguageId)
            {
                _noCompletionWordStart = WordStart(requestedAt);
                _noCompletionVersion = Model.Version;
            }

            if (list.Items.Length == 0 && snippets.Count == 0 && !cancellationToken.IsCancellationRequested && !_disposed && _completion is null
                && Model.LanguageId != ShellHost.CSharpLanguageId && typed.Length >= 3)
            {
                // The server has nothing here (e.g. YAML without a schema): the document's words (ADR 0016).
                CompleteWords();
                return;
            }

            if (cancellationToken.IsCancellationRequested || _disposed || (list.Items.Length == 0 && snippets.Count == 0) || _completion is not null)
            {
                _services.Log($"{Model.Name}: completion not shown ({list.Items.Length} items, cancelled {cancellationToken.IsCancellationRequested}, open {_completion is not null})");
                return;
            }

            var start = list.ItemDefaults?.EditRange is { } range ? Model.OffsetAt(range.Start) : WordStart(requestedAt);
            var caret = Editor.CaretOffset;
            if (caret < start || caret - start > 200)
            {
                _services.Log($"{Model.Name}: completion not shown (the caret moved away meanwhile: at {caret}, the word from {start})");
                return;
            }

            var window = NewCompletionPopup(start, caret);
            window.CloseWhenCaretAtBeginning = triggerCharacter is null || triggerCharacter == ".";
            window.RequestedAt = position;
            window.TailLength = TailLength(list.ItemDefaults?.EditRange, position, caret);
            Task<LanguageServices.Protocol.CompletionItem> Resolve(LanguageServices.Protocol.CompletionItem item) =>
                item.Data is null && item.Kind == CompletionItemKind.Snippet && item.InsertTextFormat == InsertTextFormat.Snippet
                    ? Task.FromResult(item) // our snippets: nothing to resolve
                    : embedded is not null && embeddedItems.Contains(item)
                        ? embedded.Client.ResolveCompletionAsync(item, CancellationToken.None)
                        : client.ResolveCompletionAsync(item, CancellationToken.None);
            // Commit characters: the item's, else the server's for every item (LSP); none for our snippets, nor for the
            // embedded HTML server's items unless they name theirs.
            var allCommitCharacters = CommitCharacterSet(client.Capabilities?.CompletionProvider?.AllCommitCharacters);
            foreach (var item in list.Items.OrderBy(i => i.SortText ?? i.Label, StringComparer.Ordinal).Concat(SnippetItems(triggerCharacter)))
            {
                var ours = item.Data is null && item.Kind == CompletionItemKind.Snippet && item.InsertTextFormat == InsertTextFormat.Snippet;
                var fromEmbedded = embedded is not null && embeddedItems.Contains(item);
                window.CompletionList.CompletionData.Add(new CompletionData(item, Resolve, Commit)
                {
                    CommitCharacters = ours ? new HashSet<char>() : item.CommitCharacters is { } own ? CommitCharacterSet(own) : fromEmbedded ? new HashSet<char>() : allCommitCharacters,
                });
            }

            OpenCompletion(window);
            void Select()
            {
                // Filters by the typed text and picks the best match (CompletionData.Priority breaks ties).
                if ((caret > start || window.TailLength > 0) && Editor.CaretOffset >= caret)
                {
                    window.CompletionList.SelectItem(window.FilterText(Editor.CaretOffset));
                }

                if (window.CompletionList.SelectedItem is null && list.Items.FirstOrDefault(i => i.Preselect == true) is { } preselected)
                {
                    window.CompletionList.SelectedItem = window.CompletionList.CompletionData.OfType<CompletionData>().First(d => d.Item == preselected);
                }
            }

            Select();
            if (window.TailLength > 0 && window.CompletionList.CurrentList.Count == 0)
            {
                // Nothing matches the word with its rest: the list doesn't show, and typing goes on as typing.
                window.Close();
                return;
            }

            // Again once the list is laid out: a selection made before its template applied doesn't stick (M34a).
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (_completion == window)
                {
                    Select();
                }
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            Report(ex);
        }
    }

    /// <summary>
    /// How much of the word after the caret the list's range covers (the server asked in the middle of a word replaces
    /// its rest, as Roslyn does), clamped to the caret's line: 0 when the range ends at the request's position.
    /// </summary>
    private int TailLength(LanguageServices.Protocol.Range? range, Position requestedAt, int caret)
    {
        if (range is not { } r || r.End.Line != requestedAt.Line || r.End.Character <= requestedAt.Character)
        {
            return 0;
        }

        var line = Model.Text.GetLineByOffset(caret);
        return Math.Min(r.End.Character - requestedAt.Character, line.EndOffset - caret);
    }

    /// <summary>Whether the character at <paramref name="offset"/> is part of a word (a letter, a digit or "_").</summary>
    private bool IsWordCharacterAt(int offset) =>
        offset < Model.Text.TextLength && Model.Text.GetCharAt(offset) is var c && (char.IsLetterOrDigit(c) || c == '_');

    /// <summary>The embedded language's completion at the caret (HTML at a Razor file's markup); nothing elsewhere or when it fails.</summary>
    private async Task<(EmbeddedRequest? Request, LanguageServices.Protocol.CompletionList? List)> EmbeddedCompletionAsync(int offset, Position position, CompletionContext context, CancellationToken cancellationToken)
    {
        try
        {
            if (await _services.EmbeddedAsync(Model, offset).ConfigureAwait(true) is not { } embedded)
            {
                return (null, null);
            }

            return (embedded, await embedded.Client.CompletionAsync(embedded.Uri, position, context, cancellationToken).ConfigureAwait(true));
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            _services.Log($"{Model.Name}: embedded completion failed ({ex.Message})");
            return (null, null);
        }
    }

    /// <summary>The language's snippets as completion items (not after a trigger character such as <c>.</c>).</summary>
    private IEnumerable<LanguageServices.Protocol.CompletionItem> SnippetItems(string? triggerCharacter)
    {
        if (triggerCharacter is not null && triggerCharacter != " ")
        {
            return [];
        }

        return _services.Snippets.For(Model.LanguageId).SelectMany(s => s.Prefixes.Select(prefix => new LanguageServices.Protocol.CompletionItem(prefix)
        {
            Kind = CompletionItemKind.Snippet,
            Detail = s.Name,
            InsertText = s.Body,
            InsertTextFormat = InsertTextFormat.Snippet,
            FilterText = prefix,
            SortText = prefix,
            Documentation = MarkupContent.Markdown((s.Description is { Length: > 0 } d ? d + "\n\n" : string.Empty) + "```\n" + Codalus.Workbench.Snippets.SnippetParser.ToPlainText(s.Body) + "\n```"),
        }));
    }

    /// <summary>Inserts a snippet at the caret, or around the selection (Surround With).</summary>
    public void InsertSnippet(string body, bool surround)
    {
        if (Model.IsReadOnly)
        {
            return;
        }

        var configuration = Configuration;
        var caret = Editor.CaretOffset;
        SnippetEngine.Insert(Editor.TextArea, body, caret, 0, SnippetVariables(configuration), keepSelection: surround);
        Editor.TextArea.Focus();
    }

    private Func<string, string?> SnippetVariables(Workbench.Languages.LanguageConfiguration? configuration) =>
        SnippetEngine.Variables(Model.Path, Editor.TextArea, configuration?.LineComment, configuration?.BlockComment is { } block ? (block.Start, block.End) : null);

    /// <summary>A server's commit characters (single characters only) as a set.</summary>
    private static HashSet<char> CommitCharacterSet(string[]? characters) => [.. (characters ?? []).Where(c => c.Length == 1).Select(c => c[0])];

    /// <summary>A completion item for this editor (tests: committing it as the list does).</summary>
    internal CompletionData NewCompletionData(LanguageServices.Protocol.CompletionItem item, Func<LanguageServices.Protocol.CompletionItem, Task<LanguageServices.Protocol.CompletionItem>> resolve, string commitCharacters = "") =>
        new(item, resolve, Commit) { CommitCharacters = commitCharacters.ToHashSet() };

    /// <summary>
    /// Opens the completion list over [<paramref name="start"/>, the caret) with these items, filtered by the typed text
    /// (tests); as a server's list asked for at <paramref name="requestedAt"/> whose range is <paramref name="range"/>.
    /// </summary>
    internal void OpenCompletion(int start, IEnumerable<CompletionData> items, LanguageServices.Protocol.Range? range = null, Position? requestedAt = null)
    {
        var window = NewCompletionPopup(start, Editor.CaretOffset);
        window.RequestedAt = requestedAt;
        window.TailLength = requestedAt is { } request ? TailLength(range, request, Editor.CaretOffset) : 0;
        foreach (var item in items)
        {
            window.CompletionList.CompletionData.Add(item);
        }

        OpenCompletion(window);
        window.CompletionList.SelectItem(window.FilterText(Editor.CaretOffset));
    }

    /// <summary>
    /// A commit made before its item's resolve arrived: the text it inserted, and the document's version once the commit
    /// was done (by a commit character: once the editor typed it, in the same text input).
    /// </summary>
    private sealed class LateResolve(CompletionData data, int start, int length, int typedFrom, bool byCharacter)
    {
        public CompletionData Data { get; } = data;

        public int Start { get; } = start;

        public int Length { get; } = length;

        /// <summary>Where the typed text started: additional edits (usings) apply only before it.</summary>
        public int TypedFrom { get; } = typedFrom;

        public bool ByCharacter { get; } = byCharacter;

        /// <summary>The text input whose character committed the item (by character).</summary>
        public TextInputEventArgs? Input { get; set; }

        public int? Version { get; set; }

        /// <summary>The resolved item, once it has arrived.</summary>
        public LanguageServices.Protocol.CompletionItem? Resolved { get; set; }
    }

    private LateResolve? _lateResolve;

    /// <summary>
    /// The offset now of a completion edit's end, a position in the document as it was when the list was asked for: one
    /// after the request's position moved with the typing since (<see cref="CompletionSpan.OffsetOf"/>).
    /// </summary>
    private int EndOffsetOf(Position end, ISegment segment) =>
        Math.Min(Model.Text.TextLength, segment is CompletionSpan span && span.OffsetOf(end) is { } moved ? moved : Model.OffsetAt(end));

    /// <summary>
    /// Commits a completion item without waiting for the language service (M56: the UI thread waited up to 300 ms for a
    /// resolve on every commit character): with the resolve prefetched while the item was selected if it has arrived, else
    /// with the item's own text; a resolve that arrives later applies its edits only while the document is as the commit
    /// left it.
    /// </summary>
    private void Commit(CompletionData data, ISegment segment)
    {
        _lateResolve = null;
        _ = data.Resolve(); // prefetched when the item was selected; started now at the latest
        var resolved = data.Resolved;
        if ((resolved ?? data.Item) is { InsertTextFormat: InsertTextFormat.Snippet } snippet)
        {
            // A snippet (ours, or a server's): its text goes through the snippet engine, with tab stops (M12b).
            var body = snippet.TextEdit?.NewText ?? snippet.InsertText ?? snippet.Label;
            var start = segment.Offset;
            var length = segment.Length;
            if (snippet.TextEdit is { } edit)
            {
                start = Model.OffsetAt(edit.Range.Start);
                length = Math.Max(0, Math.Max(segment.EndOffset, EndOffsetOf(edit.Range.End, segment)) - start);
            }

            SnippetEngine.Insert(Editor.TextArea, body, start, length, SnippetVariables(Configuration));
            return;
        }

        var document = Model.Text;
        using (document.RunUpdate())
        {
            // The item's edit replaces its range, which may start before the word being typed (CSS's "::after" over
            // "::af"), through what was typed since the request, and the rest of the word it covers after the caret,
            // measured from where the typing left it (CompletionSpan).
            var textEdit = resolved?.TextEdit ?? data.Item.TextEdit;
            var text = textEdit?.NewText ?? data.Item.InsertText ?? data.Item.Label;
            var replaceStart = segment.Offset;
            var replaceLength = segment.Length;
            if (textEdit is { } itemEdit && Model.OffsetAt(itemEdit.Range.Start) is var editStart && editStart <= segment.Offset)
            {
                replaceStart = editStart;
                replaceLength = Math.Max(segment.EndOffset, EndOffsetOf(itemEdit.Range.End, segment)) - editStart;
            }

            document.Replace(replaceStart, replaceLength, text);
            var caretAfter = replaceStart + text.Length + ApplyAdditionalEdits(resolved, segment.Offset);
            Editor.CaretOffset = Math.Clamp(caretAfter, 0, document.TextLength);
            if (resolved is null && data.Item.Data is not null)
            {
                _lateResolve = new LateResolve(data, replaceStart, text.Length, segment.Offset, byCharacter: data.CommitCharacter is not null);
            }
        }

        if (_lateResolve is { } late)
        {
            if (!late.ByCharacter)
            {
                late.Version = Model.Version; // committed by Enter or Tab: done
            }

            _ = ApplyLateResolveAsync(late);
        }
    }

    /// <summary>
    /// Applies a resolved item's additional edits (usings): they refer to the text when completion was requested and sit
    /// before the typed text, so applying them last-first keeps their positions valid. Returns how far they moved it.
    /// </summary>
    private int ApplyAdditionalEdits(LanguageServices.Protocol.CompletionItem? resolved, int typedFrom)
    {
        var moved = 0;
        foreach (var edit in (resolved?.AdditionalTextEdits ?? []).OrderByDescending(e => e.Range.Start.Line).ThenByDescending(e => e.Range.Start.Character))
        {
            var start = Model.OffsetAt(edit.Range.Start);
            var end = Model.OffsetAt(edit.Range.End);
            if (end <= typedFrom)
            {
                Model.Text.Replace(start, end - start, edit.NewText);
                moved += edit.NewText.Length - (end - start);
            }
        }

        return moved;
    }

    /// <summary>Waits for the resolve of an item committed without it, then applies it if it still may.</summary>
    private async Task ApplyLateResolveAsync(LateResolve late)
    {
        try
        {
            late.Resolved = await late.Data.Resolve().ConfigureAwait(true);
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            return;
        }

        TryApplyLateResolve(late);
    }

    /// <summary>
    /// Applies the resolve of an item committed without it, once both it has arrived and the commit is done (a commit
    /// character typed), if the document is still as the commit left it: its edit in place of the item's text, and its
    /// additional edits, in the commit's undo step. Typed on meanwhile, they're dropped.
    /// </summary>
    private void TryApplyLateResolve(LateResolve late)
    {
        if (late.Resolved is not { } resolved || late.Version is null || _disposed || _lateResolve != late)
        {
            return;
        }

        _lateResolve = null;
        if (late.Version != Model.Version || resolved.InsertTextFormat == InsertTextFormat.Snippet)
        {
            return;
        }

        // The text as Commit picks it, with the resolved edit. Its range refers to the text at the request, which is unchanged
        // before the commit's start: it may start before the typed word (an override completion replaces "override ToS"
        // with the whole declaration), as Commit's own edit may.
        var document = Model.Text;
        var textEdit = resolved.TextEdit ?? late.Data.Item.TextEdit;
        var text = textEdit?.NewText ?? late.Data.Item.InsertText ?? late.Data.Item.Label;
        var start = late.Start;
        if (resolved.TextEdit is { } edit && Model.OffsetAt(edit.Range.Start) is var editStart && editStart <= late.TypedFrom)
        {
            start = Math.Min(start, editStart);
        }

        var end = late.Start + late.Length;

        // An on-type format of the commit character asked for meanwhile is for the text before these edits: asked again.
        var reformat = _formatOnType is { } pending && pending.Version == late.Version ? pending.Character : null;
        document.UndoStack.StartContinuedUndoGroup();
        try
        {
            using (document.RunUpdate())
            {
                if (start != late.Start || document.GetText(start, end - start) != text)
                {
                    document.Replace(start, end - start, text);
                }

                ApplyAdditionalEdits(resolved, Math.Min(start, late.TypedFrom));
            }
        }
        finally
        {
            document.UndoStack.EndUndoGroup();
        }

        if (reformat is not null)
        {
            _ = FormatOnTypeAsync(reformat);
        }
    }

    /// <summary>Opens (or updates) signature help at the caret (Ctrl+Shift+Space, or a typed trigger).</summary>
    public void ShowSignatureHelp() => _ = SignatureHelpAsync(null, retrigger: false);

    /// <summary>
    /// How the last signature help request ended (tests): a wait without a popup was a request still unanswered, one
    /// answered with no signatures, one a newer request replaced, or one that failed, which all looked the same (Windows
    /// CI's EditorTests, runs 40318855483 and 41600182224).
    /// </summary>
    internal string SignatureHelpOutcome { get; private set; } = "not asked";

    private async Task SignatureHelpAsync(string? triggerCharacter, bool retrigger)
    {
        var cancellationToken = Restart(ref _signatureCts).Token;
        try
        {
            if (Client is not { } client)
            {
                SignatureHelpOutcome = "not asked: no language client";
                return;
            }

            var context = new SignatureHelpContext(triggerCharacter is null ? 1 : 2, triggerCharacter, retrigger);
            var caret = Editor.CaretOffset;
            SignatureHelpOutcome = $"asked at {caret.ToString(System.Globalization.CultureInfo.InvariantCulture)}, unanswered";
            var help = await client.SignatureHelpAsync(Model.Uri, Model.PositionAt(caret), context, cancellationToken).ConfigureAwait(true);
            if (cancellationToken.IsCancellationRequested || _disposed)
            {
                SignatureHelpOutcome = $"answered at {caret.ToString(System.Globalization.CultureInfo.InvariantCulture)} after a newer request (or the editor closed)";
                return;
            }

            SignatureHelpOutcome = $"answered at {caret.ToString(System.Globalization.CultureInfo.InvariantCulture)} with {(help?.Signatures.Length ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)} signature(s)";
            if (help is null || help.Signatures.Length == 0)
            {
                _signature?.Hide();
                return;
            }

            if (_signature is { } open)
            {
                open.Update(help, keepSelection: retrigger && triggerCharacter is null);
                LayoutPopups();
                return;
            }

            OpenSignature(new SignatureHelpPopup(Editor.TextArea, help, () => _colorizer.Theme));
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            SignatureHelpOutcome = $"failed: {ex.GetType().Name}: {ex.Message}";
            Report(ex);
        }
    }

    private void OnKeyUp(object? sender, KeyEventArgs e)
    {
        var modifiers = LinkModifiers(e, pressed: false);
        _link.Update(null, modifiers);
        if (_dataTip is { IsFaded: true } tip && !modifiers.HasFlag(KeyModifiers.Control) && !modifiers.HasFlag(KeyModifiers.Meta))
        {
            tip.SetFaded(false); // Ctrl let go: the tips come back (A19)
        }
    }

    /// <summary>The modifiers after a key event: a Ctrl or Cmd key's own event may not count itself yet.</summary>
    private static KeyModifiers LinkModifiers(KeyEventArgs e, bool pressed)
    {
        var own = e.Key switch
        {
            Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
            Key.LWin or Key.RWin => KeyModifiers.Meta,
            _ => KeyModifiers.None,
        };
        return pressed ? e.KeyModifiers | own : e.KeyModifiers & ~own;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        TrackCopy(e);
        _link.Update(null, LinkModifiers(e, pressed: true));
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin && _dataTip is { } tip && _hoverPopup.IsOpen
            && LinkModifiers(e, pressed: true) is var held && (held == KeyModifiers.Control || held == KeyModifiers.Meta))
        {
            tip.SetFaded(true); // Ctrl held: the tips fade and let the pointer through to the code (A19)
        }

        // The completion list and signature help take their keys first (the arrows, Enter, Tab, Escape).
        if (HandlePopupKey(e))
        {
            e.Handled = true;
            return;
        }

        if (SnippetEngine.HandleKey(Editor.TextArea, e))
        {
            e.Handled = true;
            return;
        }

        if (_inline.HandleKey(e) || _nextEdit.HandleKey(e))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (_hoverPopup.IsOpen)
            {
                _hoverPopup.IsOpen = false;
                e.Handled = true;
            }
            else if (_multiCaret.ExtraCarets.Count > 0)
            {
                _multiCaret.Clear();
                e.Handled = true;
            }
            else if (_search.IsOpen)
            {
                _search.Close(); // as AvaloniaEdit's search panel closed on Escape in the text
                e.Handled = true;
            }
        }
        else if (_multiCaret.ExtraCarets.Count > 0 && _multiCaret.HandleKey(e))
        {
            e.Handled = true;
        }
    }

    // ------------------------------------------------------------------ Quick Info

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        var point = e.GetPosition(Editor.TextArea.TextView);
        _link.Update(point, e.KeyModifiers);
        if (_hoverPopup.IsOpen && KeepsQuickInfo(point))
        {
            return;
        }

        if (_hoverPopup.IsOpen)
        {
            TraceQuickInfo($"the pointer moved away, to {point}");
        }

        _hoverPoint = point;
        _hoverPopup.IsOpen = false;
        _hoverTimer.Stop();
        _hoverTimer.Start();
    }

    /// <summary>What Quick Info did lately and why, oldest first (tests).</summary>
    internal string QuickInfoTrace => string.Join("; ", _quickInfoTrace);

    private void TraceQuickInfo(string what)
    {
        if (_quickInfoTrace.Count == 12)
        {
            _quickInfoTrace.Dequeue();
        }

        _quickInfoTrace.Enqueue($"{Environment.TickCount64 % 1_000_000} {what}");
    }

    private void OnQuickInfoClosed(object? sender, EventArgs e) => TraceQuickInfo("closed");

    /// <summary>
    /// Whether a pointer move over the text leaves Quick Info open: near where it opened, on the symbol it describes, or on
    /// its way to it. Quick Info opens just below the pointer, so the way to a button at its far right runs along the text
    /// above its top edge: while the pointer gets no more than a few pixels farther from Quick Info than it has been (as
    /// VS Code), it's heading there. A data tip is its header over the word and the child tips under it: the pointer on
    /// the text keeps them while it heads for any of them. Any other move closes Quick Info, and it's asked for where the
    /// pointer stops.
    /// </summary>
    private bool KeepsQuickInfo(Point point)
    {
        if (Math.Abs(point.X - _hoverPoint.X) + Math.Abs(point.Y - _hoverPoint.Y) < 8
            || (_quickInfoSymbol is { } symbol && DefinitionLink.IdentifierAt(Editor, point) == symbol))
        {
            return true;
        }

        var bounds = QuickInfoBounds();
        if (bounds.Count == 0)
        {
            return false;
        }

        var closest = _quickInfoClosest ?? bounds.Min(b => DistanceTo(b, _hoverPoint));
        var distance = bounds.Min(b => DistanceTo(b, point));
        if (distance > closest + 4)
        {
            return false;
        }

        _quickInfoClosest = Math.Min(closest, distance);
        return true;
    }

    /// <summary>
    /// Quick Info's bounds in the text view's coordinates, once it's laid out (its own window, or the window's overlay):
    /// one rectangle, or a data tip's header and each of its open tips.
    /// </summary>
    private IReadOnlyList<Rect> QuickInfoBounds()
    {
        if (_dataTip is { } tip && _hoverPopup.IsOpen)
        {
            return [.. tip.Bounds];
        }

        if (_hoverPopup.Child is not { Bounds.Width: > 0, Bounds.Height: > 0 } child || TopLevel.GetTopLevel(child) is null)
        {
            return [];
        }

        return [new Rect(Editor.TextArea.TextView.PointToClient(child.PointToScreen(default)), child.Bounds.Size)];
    }

    private static double DistanceTo(Rect rect, Point point)
    {
        var dx = Math.Max(Math.Max(rect.Left - point.X, 0), point.X - rect.Right);
        var dy = Math.Max(Math.Max(rect.Top - point.Y, 0), point.Y - rect.Bottom);
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    /// <summary>
    /// Quick Info is placed against the text: when the text scrolls under it (the wheel reaches the text while it's open),
    /// it would describe whatever is there now, so it closes.
    /// </summary>
    private void OnViewScrolled(object? sender, EventArgs e)
    {
        if (_hoverPopup.IsOpen && (Editor.TextArea.TextView.ScrollOffset - _quickInfoScroll).Length > 0.5)
        {
            TraceQuickInfo($"the text scrolled from {_quickInfoScroll} to {Editor.TextArea.TextView.ScrollOffset}");
            _hoverPopup.IsOpen = false;
        }
    }

    private void OnPointerExited(object? sender, PointerEventArgs e)
    {
        if (_hoverTimer.IsEnabled)
        {
            TraceQuickInfo("the pointer left the text before Quick Info was asked for");
        }

        _hoverTimer.Stop();
        _link.Clear();
    }

    private void OnHoverTimer(object? sender, EventArgs e)
    {
        _hoverTimer.Stop();
        var view = Editor.TextArea.TextView;
        if (view.GetPosition(_hoverPoint + view.ScrollOffset) is not { } position)
        {
            TraceQuickInfo($"no text at {_hoverPoint}");
            return;
        }

        var offset = Model.Text.GetOffset(position.Location);
        TraceQuickInfo($"asked at {offset} ({_hoverPoint})");
        _ = ShowQuickInfoAsync(offset, _hoverPoint, DefinitionLink.IdentifierAt(Editor, _hoverPoint));
    }

    /// <summary>Quick Info at the caret (Ctrl+K Ctrl+I).</summary>
    public void ShowQuickInfoAtCaret()
    {
        var view = Editor.TextArea.TextView;
        var location = view.GetVisualPosition(Editor.TextArea.Caret.Position, VisualYPosition.LineBottom) - view.ScrollOffset;
        _ = ShowQuickInfoAsync(Editor.CaretOffset, location);
    }

    /// <param name="symbol">The symbol under the pointer that asked for Quick Info: the pointer on it keeps Quick Info open.</param>
    private async Task ShowQuickInfoAsync(int offset, Point at, (int Start, int End)? symbol = null)
    {
        var cancellationToken = Restart(ref _hoverCts).Token;
        try
        {
            // Not while the completion list or signature help is open: they say what Quick Info would.
            if (IsIntelliSenseOpen)
            {
                TraceQuickInfo("not shown: the completion list or parameter info is open");
                return;
            }

            var diagnostics = _markers.At(offset);
            var dataTip = await DataTipAsync(offset, cancellationToken).ConfigureAwait(true);
            Hover? hover = null;
            if (dataTip is null && Client is { } client)
            {
                hover = await client.HoverAsync(Model.Uri, Model.PositionAt(offset), cancellationToken).ConfigureAwait(true);
                if (hover?.Contents.Value is not { Length: > 0 } && Model.LanguageId == ShellHost.RazorLanguageId
                    && await _services.EmbeddedAsync(Model, Math.Min(offset + 1, Model.Text.TextLength)).ConfigureAwait(true) is { } embedded)
                {
                    hover = await embedded.Client.HoverAsync(embedded.Uri, Model.PositionAt(offset), cancellationToken).ConfigureAwait(true);
                }
            }

            var hasSymbol = hover?.Description is { } described && (described.Signature.Length > 0 || described.Sections.Length > 0) || hover?.Contents.Value is { Length: > 0 };
            if (cancellationToken.IsCancellationRequested || _disposed || IsIntelliSenseOpen || (!hasSymbol && diagnostics.Count == 0 && dataTip is null))
            {
                TraceQuickInfo($"not shown at {offset}: cancelled {cancellationToken.IsCancellationRequested}, IntelliSense {IsIntelliSenseOpen}, symbol {hasSymbol}, diagnostics {diagnostics.Count} of {_markers.Segments.Count()}, data tip {dataTip is not null}");
                return;
            }

            if (!CanShowPopups)
            {
                TraceQuickInfo("not shown: the editor isn't showing");
                return; // a document opened over the editor while Quick Info was asked for
            }

            _quickInfoSymbol = symbol;
            _quickInfoClosest = null;
            _quickInfoScroll = Editor.TextArea.TextView.ScrollOffset;
            if (dataTip is not null)
            {
                // The data tip (D44): the header over the expression, its members in child tips; diagnostics above it.
                LastDataTip = dataTip;
                ShowDataTip(dataTip, offset, diagnostics);
                TraceQuickInfo(_hoverPopup.IsOpen ? $"data tip opened at {offset}" : "the data tip didn't open");
                return;
            }

            // A symbol's classified description (the C# service), else the server's Markdown, then the diagnostics.
            var markdown = hover?.Description is null && hover?.Contents.Value is { Length: > 0 } text ? MarkdownRenderer.Render(text, _services.OpenLink) : null;
            Control content = QuickInfo(hover?.Description, markdown, diagnostics);
            _dataTip = null;
            _hoverPopup.Child = new Border
            {
                Classes = { "editorHover", "intelliSense" },
                MaxWidth = 640,
                Child = content,
            };
            _hoverPopup.WindowManagerAddShadowHint = true;
            _hoverPopup.PlacementTarget = Editor.TextArea.TextView;

            // Light dismiss covers the window with a layer that takes the pointer while Quick Info is open. Over the text it
            // lets the pointer through: the text view keeps the pointer (no PointerExited, which took the Ctrl+hover link
            // away) and its moves, so moving away closes Quick Info (KeepsQuickInfo), a click (Ctrl+click) goes to the text,
            // and the wheel scrolls it (OnViewScrolled closes Quick Info). The layer lets through only to the element's
            // descendants, so it's the text view's presenter (the text and nothing else).
            _hoverPopup.OverlayInputPassThroughElement = Editor.TextArea.TextView.GetVisualParent() as IInputElement ?? Editor.TextArea;
            _hoverPopup.Placement = PlacementMode.AnchorAndGravity;
            _hoverPopup.PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
            _hoverPopup.PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
            _hoverPopup.PlacementConstraintAdjustment = Avalonia.Controls.Primitives.PopupPositioning.PopupPositionerConstraintAdjustment.All;
            _hoverPopup.HorizontalOffset = 0;
            _hoverPopup.VerticalOffset = 0;
            _hoverPopup.PlacementRect = new Rect(at.X, at.Y + 4, 1, 1);
            _hoverPopup.IsOpen = true;
            TraceQuickInfo(_hoverPopup.IsOpen ? $"opened at {at}" : "didn't open");
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            TraceQuickInfo($"failed: {ex.GetType().Name}");
            Report(ex);
        }
    }

    // ------------------------------------------------------------------ git

    public GitChangeMargin GitMargin => _gitMargin;

    public BlameMargin? Blame => _blameMargin;

    private void OnGitIndexChanged(object? sender, EventArgs e) => Ui.Post(() =>
    {
        _indexMayHaveChanged = true;
        if (!_disposed)
        {
            _gitTimer.Stop();
            _gitTimer.Start();
        }
    });

    private void OnGitTextChanged(object? sender, EventArgs e)
    {
        _gitTimer.Stop();
        _gitTimer.Start();
    }

    /// <summary>
    /// The change markers follow while the editor shows; a hidden one's wait until it's shown, and are worked out once
    /// then. Every editor, every tab behind another too, read its file's index version (a git process each) after every
    /// status refresh (M56).
    /// </summary>
    private void OnGitTimer(object? sender, EventArgs e)
    {
        _gitTimer.Stop();
        if (!IsShown)
        {
            _gitMarkersWhenShown = true;
            return;
        }

        _ = UpdateGitMarkersAsync();
    }

    /// <summary>Whether the editor shows: its view is visible in a window (not a tab behind another, nor a closed window).</summary>
    private bool IsShown => Editor.TextArea.TextView is { IsEffectivelyVisible: true } view && TopLevel.GetTopLevel(view) is not null;

    /// <summary>How many times the change markers were worked out, and the file's index version read (tests).</summary>
    internal (int Updates, int IndexReads) GitMarkerWork { get; private set; }

    /// <summary>
    /// What the file's index version is known by in its repository's status: the object id the status lists for it, HEAD's
    /// commit when the status doesn't list it (the index has HEAD's version), or null when the status can't tell (a
    /// conflict, or no status).
    /// </summary>
    internal static string? IndexKey(string path, GitStatus? status, GitFileStatus? file) => status is null ? null : file switch
    {
        null => $"{path}\nHEAD {status.Head}",
        { IsUntracked: true } => $"{path}\nuntracked",
        { IndexObject: { } blob } => $"{path}\n{blob}",
        _ => null,
    };

    /// <summary>
    /// Compares the editor's text with the file's index version and updates the change markers. The index version is read
    /// again only when the status says it's another (or can't tell, after the index changed): a save, a refresh after a
    /// command or a build's churn left it as it was, and each status refresh read it again in every editor.
    /// </summary>
    public async Task UpdateGitMarkersAsync()
    {
        var git = _services.Git;

        // The file's own repository: a solution can span several (M13b); only the open ones have a status.
        if (_disposed || Model.IsReadOnly || git.RepositoryFor(Model.Path) is not { } root)
        {
            _gitMargin.Changes = [];
            return;
        }

        var cancellationToken = Restart(ref _gitCts).Token;
        try
        {
            var comparer = Workbench.Projects.SolutionService.PathComparer;
            var service = git.ServiceFor(Model.Path);
            var repository = service.Root is { } open && comparer.Equals(open, root) ? service.Status : null;
            var status = repository?.Files.FirstOrDefault(f => comparer.Equals(f.Path, Model.Path));
            var key = IndexKey(Model.Path, repository, status);
            var work = GitMarkerWork;
            if (!_indexLoaded || (key is null ? _indexMayHaveChanged : key != _indexKey))
            {
                _indexLoaded = false;
                _indexMayHaveChanged = false;
                GitMarkerWork = (work.Updates + 1, work.IndexReads + 1);
                _indexText = await git.ShowInRepositoryAsync(Model.Path, ":", cancellationToken).ConfigureAwait(true);
                _indexLoaded = true;
                _indexKey = key;
            }
            else
            {
                _indexMayHaveChanged = false;
                GitMarkerWork = (work.Updates + 1, work.IndexReads);
            }

            var current = Model.Text.CreateSnapshot(); // made a string off the UI thread, with the diff
            var baseline = _indexText ?? (status is { IsUntracked: true } ? string.Empty : null);
            if (baseline is null)
            {
                _gitMargin.Changes = []; // ignored or outside the repository
                return;
            }

            // The index's lines, split once per read of it: each pause in typing split the whole index text again.
            var known = ReferenceEquals(_indexLinesOf, baseline) ? _indexLines : null;
            var (changes, baselineLines) = await Task.Run(() =>
            {
                var lines = known ?? LineDiff.Lines(baseline);
                return (LineDiff.Changes(lines, LineDiff.Lines(current.Text)), lines);
            }, cancellationToken).ConfigureAwait(true);
            if (!cancellationToken.IsCancellationRequested && !_disposed)
            {
                _gitMargin.Changes = changes;
                if (ReferenceEquals(baseline, _indexText))
                {
                    (_indexLinesOf, _indexLines) = (baseline, baselineLines);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (GitException ex)
        {
            Report(ex);
        }
    }

    /// <summary>Shows or hides blame annotations (blaming the editor's current text).</summary>
    public async Task ToggleBlameAsync()
    {
        if (_blameMargin is not null)
        {
            Editor.TextArea.LeftMargins.Remove(_blameMargin);
            _blameMargin = null;
            return;
        }

        if (_services.Git.RepositoryFor(Model.Path) is null)
        {
            _services.ShowMessage(Localizer.Get("msg.codeEditor.notInGitRepository", "This file is not in a git repository."));
            return;
        }

        try
        {
            var ranges = await _services.Git.BlameInRepositoryAsync(Model.Path, Model.Text.Text).ConfigureAwait(true);
            _blameMargin = new BlameMargin { Ranges = ranges };
            Editor.TextArea.LeftMargins.Insert(0, _blameMargin);
        }
        catch (GitException ex)
        {
            _services.ShowMessage(Localizer.Format("msg.codeEditor.blameFailed", "Blame failed: {0}", ex.Message));
        }
    }

    // ------------------------------------------------------------------ debugging

    /// <summary>The current statement's line in this document while the debugger is stopped here.</summary>
    public int? CurrentDebugLine()
    {
        var debugger = _services.Debugger;
        return debugger.State == DebugState.Stopped && debugger.SelectedFrame is { Source.Path: { } path } frame
               && Workbench.Projects.SolutionService.PathComparer.Equals(path, Model.Path)
            ? frame.Line
            : null;
    }

    public BreakpointMargin BreakpointMargin => _breakpointMargin;

    /// <summary>The pinned data tips over this editor (M14b), an overlay the view stacks on it.</summary>
    public PinnedDataTipLayer PinLayer { get; }

    private void OnDebuggerStopped(object? sender, StopInfo e)
    {
        OnDebuggerChanged(sender, EventArgs.Empty);
        Ui.Post(ShowExceptionHelperIfStopped);
    }

    private void OnDebuggerChanged(object? sender, EventArgs e) => Ui.Post(() =>
    {
        if (_disposed)
        {
            return;
        }

        // Closed once the program moves on, even when it stopped again before this ran (Run to Cursor, a step).
        if (_exceptionPopup is { IsOpen: true } popup
            && (_services.Debugger.State != DebugState.Stopped || !ReferenceEquals(_services.Debugger.CurrentStop, _exceptionShownFor)))
        {
            popup.IsOpen = false;
        }

        _breakpointMargin.InvalidateVisual();
        RefreshInlineValues();
        Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
    });

    // ------------------------------------------------------------------ inline values (M62)

    /// <summary>The inline values drawn now, by line (tests).</summary>
    internal IReadOnlyList<InlineValueLine> InlineValueLines => _inlineValueLines;

    /// <summary>Completes once the values of the latest stop are drawn (tests).</summary>
    internal Task InlineValuesLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// How the last refreshes of the inline values went, oldest first (failure messages): why one asked nothing, what the
    /// language service answered and the frame's scopes held, what was drawn, or what failed or was cancelled. Under
    /// heavy load the smoke test's debug.depth waited 30 s for args's value with nothing drawn, 8 times in 175 runs (WSL,
    /// 2026-11-19, docs/ci-flakes.md); the last outcome alone said a load cancelled by a newer refresh, not what that did.
    /// </summary>
    internal string InlineValuesOutcome
    {
        get
        {
            lock (_inlineValuesHistory)
            {
                return _inlineValuesHistory.Count == 0 ? "not refreshed" : string.Join(" | ", _inlineValuesHistory);
            }
        }

        private set
        {
            lock (_inlineValuesHistory)
            {
                _inlineValuesHistory.Enqueue($"{DateTime.Now:HH:mm:ss.fff} {value}");
                while (_inlineValuesHistory.Count > 6)
                {
                    _inlineValuesHistory.Dequeue();
                }
            }
        }
    }

    private readonly Queue<string> _inlineValuesHistory = new();

    /// <summary>Awaited once a refresh's answer has come, before it is used (tests: a superseded refresh's answer held until a newer one has drawn).</summary>
    internal Func<CancellationToken, Task>? InlineValuesAnswered { get; set; }

    /// <summary>
    /// At a stop in this document (the frame selected in the Call Stack), asks the language service which variables each
    /// line of the method reads, up to the current statement, and draws their values: locals and parameters from the
    /// frame's scopes, fields and auto-properties evaluated, each with a timeout. It never blocks typing or stepping: the
    /// values arrive after the stop is drawn, and a newer stop cancels them. Off the stop, they clear.
    /// </summary>
    private void RefreshInlineValues()
    {
        _inlineValuesLoad?.Cancel();
        _inlineValuesLoad = null;
        var debugger = _services.Debugger;
        if (debugger.State is not (DebugState.Stopped or DebugState.Running))
        {
            _lastInlineValues = new(StringComparer.Ordinal); // a new session starts with nothing changed
        }

        if (!_services.Options.InlineValues || CurrentDebugLine() is not { } line || debugger.SelectedFrame is not { } frame || Client is not { } client)
        {
            InlineValuesOutcome = !_services.Options.InlineValues ? "turned off" : CurrentDebugLine() is null ? "no stop in this document"
                : debugger.SelectedFrame is null ? "no selected frame" : "no language service for this document";
            _inlineValueLines = [];
            InlineValuesLoaded = Task.CompletedTask;
            return;
        }

        var load = new CancellationTokenSource();
        _inlineValuesLoad = load;
        InlineValuesOutcome = $"line {line}: asking for frame {frame.Id} ({frame.Name})";
        InlineValuesLoaded = LoadInlineValuesAsync(client, frame, line, load.Token);
    }

    private async Task LoadInlineValuesAsync(LanguageHostClient client, Codalus.Debugging.StackFrame frame, int line, CancellationToken cancellationToken)
    {
        var debugger = _services.Debugger;
        try
        {
            var stopped = new LanguageServices.Protocol.Range(new Position(line - 1, Math.Max(0, frame.Column - 1)), new Position(line - 1, Math.Max(0, frame.Column - 1)));
            var answer = await client.InlineValuesAsync(DocumentUris.FromPath(Model.Path), new LanguageServices.Protocol.Range(new Position(0, 0), new Position(line, 0)), new InlineValueContext(frame.Id, stopped), cancellationToken).ConfigureAwait(true);
            if (InlineValuesAnswered is { } answered)
            {
                await answered(cancellationToken).ConfigureAwait(true);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                // A newer refresh owns what is drawn: one that answered first had its values wiped by this one, which
                // cleared them on its way out (the smoke test's debug.depth under load, WSL, 2026-11-19: three refreshes of
                // one stop within 30 ms, the last drew args's line, the one it cancelled answered after it and drew none).
                InlineValuesOutcome = $"line {line}: cancelled by a newer refresh";
                return;
            }

            if (answer.Length == 0)
            {
                InlineValuesOutcome = $"line {line}: the language service named no values (frame {frame.Name})";
                _inlineValueLines = [];
                return;
            }

            // Locals and parameters: the frame's scopes, as Locals reads them (an expensive scope is left out).
            var variables = new Dictionary<string, string>(StringComparer.Ordinal);
            var folded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var scope in await debugger.ScopesAsync(frame).ConfigureAwait(true))
            {
                if (scope.Expensive)
                {
                    continue;
                }

                foreach (var variable in await debugger.VariablesAsync(scope.VariablesReference).ConfigureAwait(true))
                {
                    variables.TryAdd(variable.Name, variable.Value);
                    folded.TryAdd(variable.Name, variable.Value);
                }
            }

            // Fields and auto-properties: evaluated, each with a timeout, at most 40 of them.
            var evaluated = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var expression in answer.Select(v => v.Expression).OfType<string>().Distinct(StringComparer.Ordinal).Take(40))
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(1));
                try
                {
                    var result = await debugger.EvaluateInFrameAsync(expression, frame.Id, timeout.Token).ConfigureAwait(true);
                    evaluated[expression] = result.Result;
                }
                catch (Exception ex) when (ex is Codalus.Debugging.DapException or OperationCanceledException or InvalidOperationException or IOException or Codalus.Rpc.JsonRpcConnectionLostException)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }

            var now = new Dictionary<string, string>(StringComparer.Ordinal);
            var lines = new List<InlineValueLine>();
            foreach (var group in answer.GroupBy(v => v.Range.Start.Line).OrderBy(g => g.Key))
            {
                var values = new List<(string, string, bool)>();
                foreach (var value in group)
                {
                    var (name, found) = value.Expression is { } expression
                        ? (expression[(expression.LastIndexOf('.') + 1)..], evaluated.GetValueOrDefault(expression))
                        : (value.VariableName ?? "", value.CaseSensitiveLookup == false ? folded.GetValueOrDefault(value.VariableName ?? "") : variables.GetValueOrDefault(value.VariableName ?? ""));
                    if (name.Length == 0 || found is null)
                    {
                        continue;
                    }

                    now[name] = found;
                    values.Add((name, found, _lastInlineValues.TryGetValue(name, out var before) && before != found));
                }

                if (values.Count > 0)
                {
                    lines.Add(new InlineValueLine(group.Key + 1, values));
                }
            }

            if (!cancellationToken.IsCancellationRequested)
            {
                InlineValuesOutcome = $"line {line}: {answer.Length} value(s) named on {answer.Select(v => v.Range.Start.Line).Distinct().Count()} line(s), "
                    + $"{variables.Count} variable(s) in the frame's scopes ({string.Join(", ", variables.Keys.Take(8))}), {evaluated.Count} evaluated; {lines.Count} line(s) drawn";
                _inlineValueLines = lines;
                _lastInlineValues = now;
                Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Background);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            InlineValuesOutcome = $"line {line}: cancelled by a newer refresh";
        }
        catch (Exception ex) when (ex is Codalus.Debugging.DapException or InvalidOperationException or IOException or Codalus.Rpc.JsonRpcRemoteException or Codalus.Rpc.JsonRpcConnectionLostException or ObjectDisposedException)
        {
            InlineValuesOutcome = $"line {line}: failed, {ex.GetType().Name}: {ex.Message}";
            if (!cancellationToken.IsCancellationRequested)
            {
                _inlineValueLines = []; // the values are a convenience: a failed read draws none (a newer refresh's stay)
            }
        }
    }

    /// <summary>The exception helper, when the program stopped on an exception at a line of this document.</summary>
    public bool IsExceptionHelperOpen => _exceptionPopup?.IsOpen == true;

    private void ShowExceptionHelperIfStopped()
    {
        var debugger = _services.Debugger;
        if (_disposed || _exceptionPopup is not { } popup || debugger.CurrentStop is not { Reason: "exception" } stop || ReferenceEquals(stop, _exceptionShownFor)
            || CurrentDebugLine() is not { } line || line > Model.Text.LineCount)
        {
            return;
        }

        _exceptionShownFor = stop;
        var view = Editor.TextArea.TextView;
        view.EnsureVisualLines();
        var position = view.GetVisualPosition(new TextViewPosition(line, Model.Text.GetLineByNumber(line).Length + 1), VisualYPosition.LineBottom) - view.ScrollOffset;
        popup.Child = ExceptionHelper.Build(stop, debugger.ExceptionSettings, _services, () => popup.IsOpen = false, Editor);
        popup.PlacementTarget = view;
        popup.Placement = PlacementMode.AnchorAndGravity;
        popup.PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft;
        popup.PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight;
        popup.PlacementRect = new Rect(Math.Max(0, position.X - 40), Math.Max(0, position.Y + 2), 1, 1);
        popup.IsOpen = true;
    }

    /// <summary>The expression a data tip evaluates: the identifier at <paramref name="offset"/> with the member accesses before it.</summary>
    public string? ExpressionAt(int offset) => ExpressionRangeAt(offset) is { } range ? Model.Text.GetText(range.Start, range.End - range.Start) : null;

    /// <summary>Where <see cref="ExpressionAt"/>'s expression starts and ends.</summary>
    public (int Start, int End)? ExpressionRangeAt(int offset)
    {
        var text = Model.Text;
        static bool IsIdentifier(char c) => char.IsLetterOrDigit(c) || c == '_';
        if (offset >= text.TextLength || !IsIdentifier(text.GetCharAt(offset)))
        {
            if (offset == 0 || offset > text.TextLength || !IsIdentifier(text.GetCharAt(offset - 1)))
            {
                return null;
            }

            offset--;
        }

        var end = offset;
        while (end < text.TextLength && IsIdentifier(text.GetCharAt(end)))
        {
            end++;
        }

        var start = offset;
        while (true)
        {
            while (start > 0 && IsIdentifier(text.GetCharAt(start - 1)))
            {
                start--;
            }

            if (start > 1 && text.GetCharAt(start - 1) == '.' && IsIdentifier(text.GetCharAt(start - 2)))
            {
                start--;
                continue;
            }

            break;
        }

        return end > start && !char.IsDigit(text.GetCharAt(start)) ? (start, end) : null;
    }

    /// <summary>The last data tip shown (tests).</summary>
    public ViewModels.DataTipViewModel? LastDataTip { get; private set; }

    /// <summary>Shows the data tip (or Quick Info) for the expression at <paramref name="offset"/>.</summary>
    public Task ShowDataTipAsync(int offset)
    {
        var view = Editor.TextArea.TextView;
        var location = view.GetVisualPosition(new TextViewPosition(Model.Text.GetLocation(offset)), VisualYPosition.LineBottom) - view.ScrollOffset;
        return ShowQuickInfoAsync(offset, location);
    }

    /// <summary>A data tip: the expression at <paramref name="offset"/> evaluated as an expandable, editable tree.</summary>
    private async Task<ViewModels.DataTipViewModel?> DataTipAsync(int offset, CancellationToken cancellationToken)
    {
        var debugger = _services.Debugger;
        if (debugger.State != DebugState.Stopped || ExpressionRangeAt(offset) is not { } range)
        {
            return null;
        }

        var expression = Model.Text.GetText(range.Start, range.End - range.Start);
        try
        {
            var result = await debugger.EvaluateAsync(expression, "hover", cancellationToken).ConfigureAwait(true);
            var line = Model.Text.GetLineByOffset(offset).LineNumber;
            return new ViewModels.DataTipViewModel(debugger, expression, result, DataTipIcon(range))
            {
                PinExpression = Model.IsReadOnly ? null : (pinned, value) =>
                {
                    debugger.PinnedTips.Pin(Model.Path, line, pinned, value);
                    _hoverPopup.IsOpen = false;
                    // Evaluated now for its type and members: the pinned tip expands while the program is paused (A15).
                    _ = debugger.PinnedTips.RefreshAsync((e, token) => debugger.EvaluateAsync(e, "watch", token));
                },
            };
        }
        catch (Exception ex) when (ex is Codalus.Debugging.DapException or Codalus.Debugging.DapConnectionLostException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// The header's icon: the kind of the expression's last name, as the editor's semantic tokens say (a parameter, a
    /// local, a field, a property…); a local's when they say nothing.
    /// </summary>
    private string DataTipIcon((int Start, int End) range)
    {
        var last = range.End - 1;
        var location = Model.Text.GetLocation(last);
        var type = _colorizer.TokenAt(location.Line - 1, location.Column - 1);
        var name = type >= 0 && type < LanguageServices.Protocol.TokenTypes.All.Length ? LanguageServices.Protocol.TokenTypes.All[type] : null;
        return name switch
        {
            "parameter" => "symbol-parameter",
            "property" => "symbol-property",
            "field" => "symbol-field",
            "constant" => "symbol-constant",
            "event" => "symbol-event",
            "enumMember" => "symbol-enum-member",
            _ => "symbol-local",
        };
    }

    /// <summary>The data tip's header over the expression at <paramref name="offset"/>, with the diagnostics above it.</summary>
    private void ShowDataTip(ViewModels.DataTipViewModel tip, int offset, IReadOnlyList<Diagnostic> diagnostics)
    {
        var view = Editor.TextArea.TextView;
        var start = ExpressionRangeAt(offset)?.Start ?? offset;
        view.EnsureVisualLines();
        var at = new TextViewPosition(Model.Text.GetLocation(start));
        var top = view.GetVisualPosition(at, VisualYPosition.LineTop) - view.ScrollOffset;
        var bottom = view.GetVisualPosition(at, VisualYPosition.LineBottom) - view.ScrollOffset;
        var cascade = new DataTipCascade(view, _hoverPopup, tip.Root, new DataTipActions
        {
            Wheel = e =>
            {
                TraceQuickInfo($"the wheel on the data tip: {e.Delta}");
                ScrollText(e.Delta.Y * -3 * view.DefaultLineHeight);
                _hoverPopup.IsOpen = false;
            },
            NameGesture = (point, doubleClick) =>
            {
                _hoverPopup.IsOpen = false;
                if (doubleClick)
                {
                    if (DefinitionLink.IdentifierAt(Editor, point) is { } word)
                    {
                        Editor.Select(word.Start, word.End - word.Start);
                    }
                }
                else
                {
                    GoToDefinitionAt(point);
                }
            },
            FadedMove = (point, modifiers) => _link.Update(point, modifiers),
            FadedPress = (point, modifiers) =>
            {
                _hoverPopup.IsOpen = false;
                if (modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta))
                {
                    GoToDefinitionAt(point);
                }
            },
            SetValue = tip.SetValueAsync,
            ReadOnlyReason = tip.ReadOnlyReason,
            Pin = tip.PinAction,
            Close = () => _hoverPopup.IsOpen = false,
        });
        _dataTip = cascade;
        if (diagnostics.Count > 0)
        {
            cascade.SetStrip(QuickInfo(null, null, diagnostics));
        }

        _hoverPopup.Child = cascade.Content;
        _hoverPopup.WindowManagerAddShadowHint = true;
        _hoverPopup.OverlayInputPassThroughElement = view.GetVisualParent() as IInputElement ?? Editor.TextArea;
        cascade.Place(top, bottom.Y - top.Y);
        _dataTipPlace = (at, top, bottom.Y - top.Y);
        _hoverPopup.IsOpen = true;
        cascade.Opened();
    }

    /// <summary>
    /// The hover's data tip stays over its expression (D44): when the lines above it change height while it's open
    /// (the C# service's CodeLens rows or inlay hints arriving, another font size), the tips move with the text, so the header's double-click
    /// and Ctrl+click still act on the code under it. A scroll closes them instead (<see cref="OnViewScrolled"/>).
    /// </summary>
    private void OnDataTipLinesChanged(object? sender, EventArgs e)
    {
        var view = Editor.TextArea.TextView;
        var (start, placed, height) = _dataTipPlace;
        if (_dataTip is not { } tip || !_hoverPopup.IsOpen || !view.VisualLinesValid || start.Line > Editor.Document.LineCount || view.GetVisualLine(start.Line) is null)
        {
            return;
        }

        var top = view.GetVisualPosition(start, VisualYPosition.LineTop) - view.ScrollOffset;
        var bottom = view.GetVisualPosition(start, VisualYPosition.LineBottom) - view.ScrollOffset;
        if (Math.Abs(top.X - placed.X) > 0.5 || Math.Abs(top.Y - placed.Y) > 0.5 || Math.Abs(bottom.Y - top.Y - height) > 0.5)
        {
            TraceQuickInfo($"the data tip's line moved from {placed} to {top}");
            _dataTipPlace = (start, top, bottom.Y - top.Y);
            tip.Place(top, bottom.Y - top.Y);
        }
    }

    /// <summary>Scrolls the text by <paramref name="delta"/> pixels, down when positive (TextEditor.ScrollToVerticalOffset doesn't move its scroll viewer).</summary>
    private void ScrollText(double delta)
    {
        if (Editor.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } scroll)
        {
            scroll.Offset = new Vector(scroll.Offset.X, Math.Clamp(scroll.Offset.Y + delta, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height)));
        }
    }

    /// <summary>The data tip's cascade while one shows (tests).</summary>
    internal DataTipCascade? DataTip => _hoverPopup.IsOpen ? _dataTip : null;

    /// <summary>Ctrl+click at a point of the text view: Go to Definition there.</summary>
    private void GoToDefinitionAt(Point point)
    {
        var view = Editor.TextArea.TextView;
        if (view.GetPosition(point + view.ScrollOffset) is not { } position)
        {
            return;
        }

        _link.Clear();
        Editor.CaretOffset = Model.Text.GetOffset(position.Location);
        _ = GoToDefinitionAsync();
    }

    private void OnHoverClosed(object? sender, EventArgs e)
    {
        _hoverPopup.Child = null;
        _dataTip = null;
    }

    // ------------------------------------------------------------------ navigation

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _hoverPopup.IsOpen = false;
        var properties = e.GetCurrentPoint(Editor.TextArea.TextView).Properties;
        var modifiers = e.KeyModifiers;
        if (!properties.IsLeftButtonPressed)
        {
            return;
        }

        var view = Editor.TextArea.TextView;
        if (view.GetPosition(e.GetPosition(view) + view.ScrollOffset) is not { } position)
        {
            return;
        }

        var offset = Model.Text.GetOffset(position.Location);
        var primaryModifier = modifiers.HasFlag(KeyModifiers.Control) || modifiers.HasFlag(KeyModifiers.Meta);
        if (primaryModifier && modifiers.HasFlag(KeyModifiers.Alt))
        {
            // Ctrl+Alt+Click: add a caret (Alt+drag is AvaloniaEdit's box selection).
            _multiCaret.AddCaret(offset);
            e.Handled = true;
        }
        else if (primaryModifier)
        {
            // Ctrl+Click: Go to Definition.
            _link.Clear();
            Editor.CaretOffset = offset;
            _ = GoToDefinitionAsync();
            e.Handled = true;
        }
        else if (_multiCaret.ExtraCarets.Count > 0)
        {
            _multiCaret.Clear();
        }
    }

    public Task GoToDefinitionAsync() => NavigateAsync(implementation: false);

    public Task GoToImplementationAsync() => NavigateAsync(implementation: true);

    private async Task NavigateAsync(bool implementation)
    {
        if (Client is not { } client)
        {
            _services.ShowMessage(Localizer.Get("msg.codeEditor.noLanguageService", "No language service for this file."));
            return;
        }

        try
        {
            var position = Model.PositionAt(Editor.CaretOffset);
            var locations = implementation
                ? await client.ImplementationAsync(Model.Uri, position, CancellationToken.None).ConfigureAwait(true)
                : await client.DefinitionAsync(Model.Uri, position, CancellationToken.None).ConfigureAwait(true);
            if (locations.Length == 0)
            {
                _services.ShowMessage(implementation
                    ? Localizer.Get("msg.codeLens.noImplementations", "No implementations found.")
                    : Localizer.Get("msg.navigation.cannotNavigateToTheSymbol", "Cannot navigate to the symbol under the caret."));
                return;
            }

            _services.OpenLocations(locations, implementation
                ? Localizer.Get("command.editor.action.goToImplementation", "Go to Implementation")
                : Localizer.Get("command.editor.action.revealDefinition", "Go to Definition"));
        }
        catch (Exception ex) when (IsTransient(ex))
        {
            Report(ex);
        }
    }

    /// <summary>Moves the caret to an LSP position and scrolls it into view, centered.</summary>
    public void Navigate(Position position, int selectLength = 0)
    {
        var offset = Model.OffsetAt(position);
        Editor.TextArea.ClearSelection();
        Editor.CaretOffset = offset;
        if (selectLength > 0)
        {
            Editor.Select(offset, Math.Min(selectLength, Model.Text.TextLength - offset)); // a find result: the match is selected
        }

        var location = Model.Text.GetLocation(offset);
        Editor.ScrollTo(location.Line, location.Column);
        BringCaretIntoView(location.Line, attempts: 4);
        Editor.TextArea.Focus();
    }

    /// <summary>
    /// After a scroll to <paramref name="line"/>, once laid out: the scroll used estimated heights for the lines it hadn't
    /// built, and lines with a CodeLens or inlay rows above them are taller, so far down a file it fell short and the line
    /// stayed off screen (Git Changes opening a file at a change on line 150). While the line isn't among the built ones,
    /// it scrolls again with the heights now known; then makes the caret visible.
    /// </summary>
    private void BringCaretIntoView(int line, int attempts) =>
        Dispatcher.UIThread.Post(() =>
        {
            if (_disposed || Editor.TextArea.Caret.Line != line)
            {
                return; // moved on meanwhile
            }

            var view = Editor.TextArea.TextView;
            view.EnsureVisualLines();
            var shown = view.VisualLinesValid ? view.GetVisualLine(line) : null;
            var inView = shown is not null
                && shown.VisualTop >= view.VerticalOffset
                && shown.VisualTop + shown.Height <= view.VerticalOffset + view.Bounds.Height;
            if (!inView && attempts > 0)
            {
                Editor.ScrollTo(line, Editor.TextArea.Caret.Column);
                BringCaretIntoView(line, attempts - 1);
                return;
            }

            view.MakeVisible(Editor.TextArea.Caret.CalculateCaretRectangle());
        }, DispatcherPriority.Background);

    // ------------------------------------------------------------------ teardown

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CloseIntelliSense();
        _hoverPopup.Closed -= OnHoverClosed;
        Editor.TextArea.TextView.AttachedToVisualTree -= OnViewAttached;
        Editor.TextArea.TextView.DetachedFromVisualTree -= OnViewDetached;
        _grammar?.Dispose();
        _insights.Dispose();
        _inline.Dispose();
        _nextEdit.Dispose();
        _gitTimer.Stop();
        _gitCts?.Cancel();
        _gitCts?.Dispose();
        _services.Git.IndexChanged -= OnGitIndexChanged;
        Model.Text.TextChanged -= OnGitTextChanged;
        Editor.TextArea.LeftMargins.Remove(_gitMargin);
        if (_blameMargin is not null)
        {
            Editor.TextArea.LeftMargins.Remove(_blameMargin);
        }

        if (_attached)
        {
            _dockable.Detach(this);
        }
        foreach (var cts in new[] { _tokensCts, _foldingCts, _highlightCts, _completionCts, _signatureCts, _hoverCts, _wordsCts })
        {
            cts?.Cancel();
            cts?.Dispose();
        }

        _hoverTimer.Stop();
        _completion?.Close();
        _signature?.Close();
        _services.Options.PropertyChanged -= OnOptionsChanged;
        Editor.TextArea.TextPasted -= OnTextPasted;
        _services.ThemeChanged -= OnThemeChanged;
        _services.Diagnostics.Changed -= OnDiagnosticsChanged;
        Model.ContentChanged -= OnContentChanged;
        Model.Reloaded -= OnReloaded;
        Model.PropertyChanged -= OnModelPropertyChanged;
        Model.Text.Changing -= OnDocumentChanging;
        FoldingManager.Uninstall(_folding);
        _search.Detach();
        _multiCaret.Dispose();
        var view = Editor.TextArea.TextView;
        view.LineTransformers.Remove(_colorizer);
        view.LineTransformers.Remove(_markers);
        view.LineTransformers.Remove(_link);
        view.LineTransformers.Remove(_longLines);
        _longLines.Detach();
        _link.Dispose();
        view.BackgroundRenderers.Remove(_highlights);
        view.BackgroundRenderers.Remove(_markers);
        view.BackgroundRenderers.Remove(_debugLines);
        Editor.TextArea.LeftMargins.Remove(_breakpointMargin);
        _breakpointMargin.Detach();
        Editor.TextArea.LeftMargins.Remove(_testMargin);
        _testMargin.Detach();
        Editor.TextArea.LeftMargins.Remove(_benchmarkMargin);
        _benchmarkMargin.Detach();
        _bookmarkMargin.Detach();
        Editor.TextArea.LeftMargins.Remove(_coverageMargin);
        _coverageMargin.Detach();
        Editor.TextArea.LeftMargins.Remove(_hotLineMargin);
        _hotLineMargin.Detach();
        Editor.TextArea.ContextRequested -= OnContextRequested;
        _services.Debugger.StateChanged -= OnDebuggerChanged;
        _services.Debugger.FrameChanged -= OnDebuggerChanged;
        _services.Debugger.Stopped -= OnDebuggerStopped;
        PinLayer.Detach();
        view.ScrollOffsetChanged -= OnViewChanged;
        view.ScrollOffsetChanged -= OnViewScrolled;
        view.VisualLinesChanged -= OnViewChanged;
        view.VisualLinesChanged -= OnDataTipLinesChanged;
        view.PointerMoved -= OnPointerMoved;
        view.PointerExited -= OnPointerExited;
        _hoverPopup.Closed -= OnQuickInfoClosed;
        view.PointerPressed -= OnPointerPressed;
        Editor.TextArea.Caret.PositionChanged -= OnCaretChanged;
        Editor.TextArea.SelectionChanged -= OnCaretChanged;
        Editor.TextArea.TextEntering -= OnTextEntering;
        Editor.TextArea.TextEntered -= OnTextEntered;
        Editor.TextArea.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        Editor.TextArea.RemoveHandler(InputElement.KeyUpEvent, OnKeyUp);
    }
}

/// <summary>Path comparison of the platform (case-insensitive on Windows and macOS).</summary>
internal static class SolutionPaths
{
    public static StringComparer Comparer => Codalus.Workbench.Projects.SolutionService.PathComparer;
}
