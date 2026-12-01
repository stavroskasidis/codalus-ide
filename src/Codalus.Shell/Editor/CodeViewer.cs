using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Codalus.LanguageServices.Protocol;
using Location = Codalus.LanguageServices.Protocol.Location;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Editor;

/// <summary>
/// A read-only code view with a highlighted range: Peek Definition and the Code Definition window (M12a), Entity
/// Framework's debug view, an HTTP response. It has no language service of its own: C# and Visual Basic take the editor's
/// colors from their grammar (<see cref="EditorColors"/>), other languages their TextMate colors.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The grammar's colorizer lives while the viewer is attached: it's disposed on detach and by Release.")]
public sealed class CodeViewer : UserControl
{
    private readonly IEditorServices _services;
    private readonly RangeHighlight _highlight = new();
    private readonly LongLineCutter _longLines;
    private TintColorizer? _grammar;
    private GrammarColorizer? _grammarColors;
    private string? _scope;
    private bool _attached;

    /// <summary>Whether the grammar's colors are installed (tests).</summary>
    internal bool HasGrammar => _grammar is not null;

    public CodeViewer(IEditorServices services, EditorFont font)
    {
        _services = services;
        Editor = new TextEditor
        {
            IsReadOnly = true,
            ShowLineNumbers = true,
            Padding = new Thickness(4, 2, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = font.Family,
            FontSize = font.Size,
        };
        Editor.Bind(TextEditor.BackgroundProperty, this.GetResourceObservable("Shell.Editor.Background"));
        Editor.Bind(TextEditor.ForegroundProperty, this.GetResourceObservable("Shell.Editor.Foreground"));
        Editor.Bind(TextEditor.LineNumbersForegroundProperty, this.GetResourceObservable("Shell.Editor.LineNumbers"));
        Editor.TextArea.TextView.BackgroundRenderers.Add(_highlight);

        // Long lines are cut as in the editor (M56): Peek Definition into a minified file drew its whole line at each redraw.
        _longLines = new LongLineCutter(Editor.TextArea, () => this.TryFindResource("Shell.Editor.InlayHint.Foreground", ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray);
        Editor.TextArea.TextView.LineTransformers.Add(_longLines);
        AutomationProperties.SetName(Editor, Localizer.Get("msg.codeViewer.definitionReadOnly", "Definition (read-only)"));
        Content = Editor;
        services.ThemeChanged += OnThemeChanged;
    }

    public TextEditor Editor { get; }

    /// <summary>
    /// Colors C# and Visual Basic in the editor theme's colors, the editor's, from their grammar's scopes
    /// (<see cref="GrammarColorizer"/>), instead of the TextMate theme of a view without a language service (M34h: Add
    /// New Item's preview; every read-only view since M65, Peek Definition's and the Code Definition window's among them,
    /// which drew C# in TextMate's colors beside the editor's). Other languages keep their TextMate colors, which are the
    /// editor's for them too. False only in tests of the TextMate grammar's life.
    /// </summary>
    public bool EditorColors { get; init; } = true;

    /// <summary>The colorizer of <see cref="EditorColors"/>, or null when the language is colored by TextMate (tests).</summary>
    public GrammarColorizer? GrammarColors => _grammarColors;

    /// <summary>
    /// As high as its text, without line numbers or a vertical scroll bar: a code block among other content that scrolls
    /// (AI Chat's answers, M34h). Long lines still scroll sideways.
    /// </summary>
    public bool FitsContent
    {
        get => !Editor.ShowLineNumbers && Editor.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled;
        init
        {
            if (value)
            {
                Editor.ShowLineNumbers = false;
                Editor.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
                Editor.Options.AllowScrollBelowDocument = false;
                Editor.Padding = new Thickness(12, 8, 8, 8);
            }
        }
    }

    /// <summary>
    /// Shows <paramref name="text"/> without colors (code still being written, M34h: nothing is tokenized while it
    /// grows). <see cref="Show"/> colors it later.
    /// </summary>
    public void ShowPlain(string text)
    {
        RemoveGrammar();
        _scope = null;
        RemoveGrammarColors();
        // The length first: the document's text is made a string for the comparison.
        if (Editor.Document.TextLength != text.Length || Editor.Document.Text != text)
        {
            Editor.Document = new TextDocument(text);
        }

        _highlight.Set(0, 0);
        Editor.TextArea.TextView.Redraw();
    }

    /// <summary>Adds <paramref name="text"/> at the end of what is shown: the lines laid out already stay as they are.</summary>
    public void Append(string text) => Editor.Document.Insert(Editor.Document.TextLength, text);

    /// <summary>Shows <paramref name="text"/> with <paramref name="highlight"/> marked and scrolled into view.</summary>
    public void Show(string text, string? languageId, LanguageServices.Protocol.Range? highlight)
    {
        if (Editor.Document.TextLength != text.Length || Editor.Document.Text != text)
        {
            Editor.Document = new TextDocument(text);
            RemoveGrammar();
            _scope = null;
        }

        var scope = _services.TextMate.GrammarScopeFor(languageId);
        if (EditorColors && languageId is "csharp" or "vb")
        {
            ShowWithEditorColors(languageId);
        }
        else if (scope != _scope || _grammarColors is not null)
        {
            RemoveGrammarColors();
            _scope = scope;
            RemoveGrammar();
            InstallGrammar();
        }
        else
        {
            InstallGrammar(); // the grammar left with the viewer's last detach
        }

        _highlight.Brush = this.TryFindResource("Shell.Selection", ActualThemeVariant, out var resource) && resource is IBrush brush ? brush : Brushes.LightBlue;
        if (highlight is { } range && range.Start.Line < Editor.Document.LineCount)
        {
            var line = Editor.Document.GetLineByNumber(range.Start.Line + 1);
            var start = Math.Min(line.EndOffset, line.Offset + range.Start.Character);
            var endLine = Editor.Document.GetLineByNumber(Math.Min(Editor.Document.LineCount, range.End.Line + 1));
            var end = Math.Min(endLine.EndOffset, endLine.Offset + range.End.Character);
            _highlight.Set(start, Math.Max(start, end));
            Editor.TextArea.Caret.Offset = start;
            Editor.ScrollTo(line.LineNumber, 1);
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                // The definition near the top, with three lines of context above it. (TextEditor.ScrollToVerticalOffset
                // did nothing: the definition was the first line shown.)
                Editor.ScrollToY((line.LineNumber - 4) * Editor.TextArea.TextView.DefaultLineHeight);
            }, Avalonia.Threading.DispatcherPriority.Background);
        }
        else
        {
            _highlight.Set(0, 0);
        }

        Editor.TextArea.TextView.Redraw();
    }

    private void ShowWithEditorColors(string languageId)
    {
        RemoveGrammar();
        _scope = null;
        if (_grammarColors is null)
        {
            _grammarColors = new GrammarColorizer();
            Editor.TextArea.TextView.LineTransformers.Add(_grammarColors);
            KeepLongLinesLast();
        }

        _grammarColors.Theme = _services.Theme;
        // The same text shown again (a peek or a result view's refresh): its tokens stand. Keyed by the grammar's scope and
        // the languages' generation (each TokenizerFor is a new tokenizer, and a plugin's grammar can replace a bundled one
        // under the same scope).
        var tokenized = (Editor.Document, Editor.Document.Version, _services.TextMate.GrammarScopeFor(languageId), _services.TextMate.Generation, _grammarColors);
        if (Equals(_tokenized, tokenized))
        {
            return;
        }

        if (tokenized.Item3 is not null && _services.TextMate.TokenizerFor(languageId) is { } tokenizer)
        {
            _grammarColors.Tokenize(Editor.Document, tokenizer);
            _tokenized = tokenized;
            Tokenizations++;
        }
        else
        {
            _grammarColors.Clear();
            _tokenized = null;
        }
    }

    /// <summary>What the grammar colors were last made for: the document, its version, the grammar's scope, the languages' generation and the colorizer.</summary>
    private object? _tokenized;

    /// <summary>How many times the text was tokenized (tests).</summary>
    internal int Tokenizations { get; private set; }

    /// <summary>The cut of long lines after the colorizers (a grammar's is added last): nothing draws past it.</summary>
    private void KeepLongLinesLast()
    {
        var transformers = Editor.TextArea.TextView.LineTransformers;
        if (transformers[^1] != _longLines)
        {
            transformers.Remove(_longLines);
            transformers.Add(_longLines);
        }
    }

    private void RemoveGrammar()
    {
        if (_grammar is { } grammar)
        {
            _grammar = null;
            Editor.TextArea.TextView.LineTransformers.Remove(grammar);
            grammar.Dispose();
        }
    }

    private void RemoveGrammarColors()
    {
        if (_grammarColors is not null)
        {
            Editor.TextArea.TextView.LineTransformers.Remove(_grammarColors);
            _grammarColors = null;
        }
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        _grammar?.SetTheme(_services.TextMate.ThemeFor(_services.Theme.Id));
        if (_grammarColors is not null)
        {
            _grammarColors.Theme = _services.Theme;
            Editor.TextArea.TextView.Redraw();
        }
    }

    /// <summary>Stops following the theme and releases the grammar (the view closed).</summary>
    public void Release()
    {
        _services.ThemeChanged -= OnThemeChanged;
        RemoveGrammar();
        _longLines.Detach();
    }

    /// <summary>
    /// The grammar's colors, while the viewer is in a window: a viewer whose owner never releases it (a tool window's:
    /// Code Definition, an HTTP response) doesn't keep tokenizing (nor its lines' states) after its window closed.
    /// </summary>
    private void InstallGrammar()
    {
        if (_grammar is not null || _scope is not { } scope || !_attached)
        {
            return;
        }

        try
        {
            _grammar = new TintColorizer(Editor.TextArea.TextView, _services.TextMate, scope, _services.TextMate.ThemeFor(_services.Theme.Id), _services.Log);
            Editor.TextArea.TextView.LineTransformers.Add(_grammar);
            KeepLongLinesLast();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Log("TextMate: " + ex.Message);
            RemoveGrammar();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        InstallGrammar();
    }

    /// <summary>Leaving its window (closed, or the pane moving): the grammar goes, and comes back with the next attach.</summary>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        RemoveGrammar();
        base.OnDetachedFromVisualTree(e);
    }

    private sealed class RangeHighlight : IBackgroundRenderer
    {
        private (int Start, int End) _range;

        public IBrush Brush { get; set; } = Brushes.LightBlue;

        public KnownLayer Layer => KnownLayer.Background;

        public void Set(int start, int end) => _range = (start, end);

        public void Draw(TextView textView, DrawingContext drawingContext)
        {
            if (_range.End <= _range.Start || !textView.VisualLinesValid)
            {
                return;
            }

            var builder = new BackgroundGeometryBuilder { CornerRadius = 2 };
            builder.AddSegment(textView, new TextSegment { StartOffset = _range.Start, EndOffset = Math.Min(_range.End, textView.Document.TextLength) });
            if (builder.CreateGeometry() is { } geometry)
            {
                drawingContext.DrawGeometry(Brush, null, geometry);
            }
        }
    }
}

/// <summary>
/// Peek Definition (Alt+F12, M12a): the definition in a popup under the caret's line, without leaving the file.
/// Escape closes it; Enter, double-click or "Open" opens the definition as a document.
/// </summary>
public sealed class PeekPresenter
{
    private readonly Popup _popup;
    private readonly CodeViewer _viewer;
    private readonly TextBlock _title = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private Location? _location;

    public PeekPresenter(Control owner, IEditorServices services, EditorFont font, Func<Location, Task> open)
    {
        _viewer = new CodeViewer(services, font) { Height = 260 };
        var openButton = new Button { Content = Localizer.Get("msg.codeViewer.open", "Open"), Classes = { "toolbar" }, Margin = new Thickness(4, 2) };
        openButton.Click += (_, _) => OpenAndClose(open);
        var closeButton = new Button { Classes = { "toolbar" }, Content = new Icon { Kind = "close", Width = 12, Height = 12 }, Margin = new Thickness(0, 2, 4, 2) };
        closeButton.Click += (_, _) => Close();
        AutomationProperties.SetName(closeButton, Localizer.Get("msg.codeViewer.closePeek", "Close peek"));
        var header = new DockPanel { Children = { closeButton, openButton, _title } };
        DockPanel.SetDock(closeButton, Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(openButton, Avalonia.Controls.Dock.Right);
        var headerBorder = new Border { Child = header, BorderThickness = new Thickness(0, 0, 0, 1) };
        headerBorder.Bind(Border.BackgroundProperty, owner.GetResourceObservable("Shell.Panel"));
        headerBorder.Bind(Border.BorderBrushProperty, owner.GetResourceObservable("Shell.Border"));
        var body = new DockPanel { Children = { headerBorder, _viewer } };
        DockPanel.SetDock(headerBorder, Avalonia.Controls.Dock.Top);
        var frame = new Border { Child = body, BorderThickness = new Thickness(1, 2, 1, 2) };
        frame.Bind(Border.BorderBrushProperty, owner.GetResourceObservable("Shell.Accent"));
        _popup = new Popup
        {
            Child = frame,
            IsLightDismissEnabled = true,
            PlacementTarget = owner,
            Placement = PlacementMode.AnchorAndGravity,
            PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.TopLeft,
            PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
        };
        _popup.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                OpenAndClose(open);
                e.Handled = true;
            }
        };
        _viewer.Editor.TextArea.DoubleTapped += (_, _) => OpenAndClose(open);
        AutomationProperties.SetName(frame, Localizer.Get("msg.codeViewer.peekDefinition", "Peek Definition"));
    }

    public bool IsOpen => _popup.IsOpen;

    /// <summary>The popup; the editor view adds it to its tree.</summary>
    public Popup Popup => _popup;

    /// <summary>The viewer (tests).</summary>
    public CodeViewer Viewer => _viewer;

    /// <summary>Opens the peek at <paramref name="anchor"/> (the caret line's bottom-left, in the owner's coordinates).</summary>
    public void Show(Rect anchor, double width, Location location, string title, string text, string? languageId)
    {
        _location = location;
        _title.Text = title;
        _viewer.Width = Math.Max(300, width);
        _popup.PlacementRect = anchor;
        _popup.IsOpen = true;
        _viewer.Show(text, languageId, location.Range);
        _viewer.Editor.TextArea.Focus();
    }

    public void Close()
    {
        _popup.IsOpen = false;
    }

    private void OpenAndClose(Func<Location, Task> open)
    {
        Close();
        if (_location is { } location)
        {
            _ = open(location);
        }
    }

    /// <summary>Closes the popup and releases the viewer (the editor closed).</summary>
    public void Release()
    {
        _popup.IsOpen = false;
        _viewer.Release();
    }
}
