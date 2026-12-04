using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using Codalus.LanguageServices.Protocol;
using Location = Codalus.LanguageServices.Protocol.Location;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Editor;

/// <summary>
/// The view of a <see cref="CodeEditorDocument"/>: a project-context bar (multi-targeted projects only), the editor
/// with its minimap, and optionally a second editor on the same text above it (Window → Split). A Markdown file's editors
/// have its live preview beside them (<see cref="MarkdownSplit"/>). Built in code so the
/// editor controls can be wired directly; colors come from theme resources. The view lives as long as its tab: Dock
/// detaches the views of inactive tabs and the document keeps them for reuse; closing the tab disposes it.
/// </summary>
public sealed class CodeEditorView : UserControl, IPaneView
{
    private readonly CodeEditorDocument _document;
    private readonly IEditorServices _services;
    private readonly EditorFont _font;
    private readonly Grid _editors = new();
    private readonly ComboBox _context = new() { MinWidth = 140, Margin = new Thickness(4, 2) };
    private readonly Border _contextBar;
    private readonly Border _largeFileBar;
    private readonly Border _readOnlyBar;
    private readonly TextBlock _readOnlyText = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Popup _hover = new() { IsLightDismissEnabled = true };
    private readonly Popup _exception = new() { IsLightDismissEnabled = true };
    private PeekPresenter? _peek;
    private LensResultsPresenter? _lensResults;
    private Avalonia.Input.InputElement? _lensReturnFocus;
    private EditorParts? _primary;
    private EditorParts? _split;
    private readonly NavigationBar _navigationBar = new();
    private readonly DockPanel _layout = new();
    private readonly bool _markdownPreview;
    private MarkdownSplit? _markdown;

    /// <summary>One editor of the view (the primary, or the split above it) and its chrome.</summary>
    private sealed record EditorParts(TextEditor Editor, CodeEditorController Controller, Minimap Minimap, StickyScroll Sticky, OverviewRuler Ruler, ChangePeek ChangePeek);
    private readonly Button _lightbulb = new()
    {
        Classes = { "toolbar" },
        Padding = new Thickness(1),
        IsVisible = false,
        Content = new Icon { Kind = "lightbulb", Width = 14, Height = 14 },
    };
    private bool _updatingContext;

    /// <param name="markdownPreview">Whether a Markdown file gets its preview beside the text (not in Code Search's preview).</param>
    public CodeEditorView(CodeEditorDocument document, IEditorServices services, EditorFont font, bool markdownPreview = true)
    {
        _document = document;
        _services = services;
        _font = font;
        _markdownPreview = markdownPreview;

        _contextBar = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { new TextBlock { Text = Localizer.Get("msg.editor.projectContextLabel", "Project context:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }, _context },
            },
            IsVisible = false,
        };
        _contextBar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Shell.Border"));

        // Large-file mode (M56): what the editor leaves out of a file this large, as VS Code's notice says.
        _largeFileBar = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(8, 3),
            Child = new TextBlock
            {
                Text = Localizer.Get("msg.editor.largeFile", "This file is large: colors, folding, CodeLens and the language service are off for it, so the editor stays responsive."),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            },
            IsVisible = document.Model.IsLarge,
        };
        _largeFileBar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Shell.Border"));

        // A file read-only on disk, edited (plugin API 1.6.0's read-only handling): the edits stay in the editor until the
        // file is made writable, by its source control or by Make Writable here; saving asks first.
        var makeWritable = new Button { Content = Localizer.Get("msg.editor.makeWritable", "Make Writable"), Classes = { "link" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        makeWritable.Click += (_, _) =>
        {
            try
            {
                _document.Model.MakeWritable();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _readOnlyText.Text = Localizer.Format("msg.editor.couldNotMakeWritable", "Could not make {0} writable: {1}", _document.Model.Name, ex.Message);
            }
        };
        DockPanel.SetDock(makeWritable, Avalonia.Controls.Dock.Right);
        _readOnlyBar = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(8, 3),
            Child = new DockPanel
            {
                Children =
                {
                    makeWritable,
                    new Icon { Kind = "lock", Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, [DockPanel.DockProperty] = Avalonia.Controls.Dock.Left },
                    _readOnlyText,
                },
            },
            IsVisible = false,
        };
        AutomationProperties.SetName(_readOnlyBar, Localizer.Get("msg.editor.readOnlyFile", "This file is read-only"));
        _readOnlyBar.Bind(Border.BorderBrushProperty, this.GetResourceObservable("Shell.Border"));
        UpdateReadOnlyBar();
        _lightbulb.Click += (_, _) => _ = _services.ShowCodeActionsAsync();
        AutomationProperties.SetName(_lightbulb, Localizer.Get("msg.editor.showQuickActions", "Show quick actions (Ctrl+.)"));
        ToolTip.SetTip(_lightbulb, Localizer.Get("msg.editor.quickActions", "Quick actions (Ctrl+.)"));
        _context.SelectionChanged += OnContextSelected;
        AutomationProperties.SetName(_context, Localizer.Get("msg.editor.projectContext", "Project context"));

        // The editors fill the dock panel; popups sit beside it in a plain panel. (They used to be the dock panel's
        // last children: the last one took the fill, and the editors were docked left at their content's width, so the
        // minimap followed the longest line instead of the editor's right edge; M34a.)
        var layout = _layout;
        DockPanel.SetDock(_contextBar, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_navigationBar, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_largeFileBar, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_readOnlyBar, Avalonia.Controls.Dock.Top);
        layout.Children.Add(_readOnlyBar);
        layout.Children.Add(_largeFileBar);
        layout.Children.Add(_contextBar);
        layout.Children.Add(_navigationBar);
        layout.Children.Add(_editors);
        var root = new Panel();
        root.Children.Add(layout);
        root.Children.Add(_hover);
        root.Children.Add(_exception);
        Content = root;
        Build();
    }

    /// <summary>The Markdown preview beside the text, for a Markdown file (null otherwise).</summary>
    public MarkdownSplit? MarkdownSplit => _markdown;

    /// <summary>Adds the preview beside the text when the document is Markdown, or removes it when its language changed.</summary>
    private void UpdateMarkdownPreview()
    {
        var wanted = _markdownPreview && _primary is not null && _document.Model.LanguageId == "markdown" && _services.MarkdownSplit is not null;
        if (wanted == _markdown is not null)
        {
            return;
        }

        _layout.Children.Remove((Control?)_markdown ?? _editors);
        if (_markdown is { } markdown)
        {
            markdown.Release();
            markdown.Children.Remove(_editors);
            _markdown = null;
            _layout.Children.Add(_editors);
            return;
        }

        // A large file opens with it collapsed (rendering it is as costly as the colors large-file mode leaves out).
        _markdown = new MarkdownSplit(_editors, _document.Model, _services.MarkdownSplit!, _services.OpenLink, () => _primary?.Editor, startCollapsed: _document.Model.IsLarge);
        _layout.Children.Add(_markdown);
    }

    private void OnModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CodeDocument.LanguageId))
        {
            Ui.Post(UpdateMarkdownPreview);
        }
        else if (e.PropertyName == nameof(CodeDocument.ShowsReadOnlyBar))
        {
            Ui.Post(UpdateReadOnlyBar);
        }
    }

    public TextEditor Editor => _primary?.Editor ?? throw new InvalidOperationException("The view is not attached.");

    public CodeEditorController Controller => _primary?.Controller ?? throw new InvalidOperationException("The view is not attached.");

    public Minimap Minimap => _primary?.Minimap ?? throw new InvalidOperationException("The view is not attached.");

    public bool IsSplit => _split is not null;

    /// <summary>The type and member drop-downs (tests).</summary>
    public NavigationBar NavigationBar => _navigationBar;

    /// <summary>Shows the bar saying the file is read-only while the document is edited and its file still is.</summary>
    private void UpdateReadOnlyBar()
    {
        var shows = _document.Model.ShowsReadOnlyBar;
        if (shows && !_readOnlyBar.IsVisible)
        {
            _readOnlyText.Text = Localizer.Get("msg.editor.readOnlyFileEdited", "This file is read-only. Your changes stay in the editor until it is made writable; saving asks first.");
        }

        _readOnlyBar.IsVisible = shows;
    }

    /// <summary>Whether the bar saying the file is read-only shows (tests).</summary>
    internal bool ShowsReadOnlyBar => _readOnlyBar.IsVisible;

    /// <summary>Whether the bar saying the file opened in large-file mode shows (tests).</summary>
    internal bool ShowsLargeFileBar => _largeFileBar.IsVisible;

    /// <summary>The primary editor's sticky scroll and overview ruler (tests).</summary>
    public StickyScroll StickyScroll => _primary?.Sticky ?? throw new InvalidOperationException("The view is not attached.");

    public OverviewRuler OverviewRuler => _primary?.Ruler ?? throw new InvalidOperationException("The view is not attached.");

    /// <summary>The Peek Definition popup, once shown (tests).</summary>
    public PeekPresenter? Peek => _peek;

    /// <summary>The primary editor's change peek (ADR 0008).</summary>
    public ChangePeek ChangePeek => _primary?.ChangePeek ?? throw new InvalidOperationException("The view is not attached.");

    /// <summary>
    /// Peek Change: the change peek of the editor with the focus (the split one, or the primary) at its caret's change,
    /// opened or closed. False when the caret's line has no change.
    /// </summary>
    public bool ToggleChangePeek()
    {
        var parts = _split is { } split && (split.Editor.IsKeyboardFocusWithin || split.ChangePeek.Frame?.IsKeyboardFocusWithin == true) ? split : _primary;
        return parts is not null && (parts.ChangePeek.IsOpen && parts.ChangePeek.Frame?.IsKeyboardFocusWithin == true
            ? Close(parts.ChangePeek)
            : parts.ChangePeek.ToggleAtCaret());

        static bool Close(ChangePeek peek)
        {
            peek.Close();
            return true;
        }
    }

    /// <summary>Shows a definition in a popup under the caret's line (Peek Definition, Alt+F12).</summary>
    public void ShowPeek(Location location, string title, string text, string? languageId)
    {
        if (_primary is not { } primary)
        {
            return;
        }

        if (_peek is null)
        {
            _peek = new PeekPresenter(primary.Editor, _services, _font, l =>
            {
                _services.OpenLocations([l], title);
                return Task.CompletedTask;
            });
            ((Panel)Content!).Children.Add(_peek.Popup);
        }

        var view = primary.Editor.TextArea.TextView;
        var caret = primary.Editor.TextArea.Caret;
        var bottom = view.GetVisualPosition(new AvaloniaEdit.TextViewPosition(caret.Line, 1), AvaloniaEdit.Rendering.VisualYPosition.LineBottom) - view.ScrollOffset;
        var origin = view.TranslatePoint(new Point(0, bottom.Y), primary.Editor) ?? new Point(0, 0);
        _peek.Show(new Rect(origin.X, origin.Y, 1, 1), primary.Editor.Bounds.Width - origin.X - 24, location, title, text, languageId);
    }

    /// <summary>The CodeLens popup, once shown (tests).</summary>
    public LensResultsPresenter? LensResults => _lensResults;

    /// <summary>
    /// The popup style's CodeLens results (<c>editor.codeLensStyle</c>): a list under the clicked count, at
    /// <paramref name="anchor"/> in <paramref name="target"/> (the text view of the pane that was clicked), which gives
    /// the focus back to <paramref name="returnFocus"/> (that pane's text area) when it closes.
    /// </summary>
    public void ShowLensResults(Visual target, Point anchor, string title, IReadOnlyList<LensResultItem> items, Func<Location, Task> open, Action openWindow, Avalonia.Input.InputElement returnFocus)
    {
        if (_primary is null)
        {
            return;
        }

        if (_lensResults is null)
        {
            _lensResults = new LensResultsPresenter(this);
            _lensResults.Popup.Closed += (_, _) =>
            {
                if (_primary is not null && _lensReturnFocus is { } back && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null or ListBoxItem)
                {
                    back.Focus(); // Escape: back to the code of the pane it was opened from
                }
            };
            ((Panel)Content!).Children.Add(_lensResults.Popup);
        }

        _lensReturnFocus = returnFocus;
        _lensResults.Show(target, anchor, title, items, open, openWindow);
    }

    /// <summary>The lightbulb next to the caret's line when it has diagnostics: click for code fixes (or Ctrl+.).</summary>
    private void OnLightbulbChanged(object? sender, EventArgs e)
    {
        if (_primary is not { } primary || primary.Controller.LightbulbLine is not { } line || _document.Model.IsReadOnly)
        {
            _lightbulb.IsVisible = false;
            return;
        }

        var view = primary.Editor.TextArea.TextView;
        var top = view.GetVisualPosition(new AvaloniaEdit.TextViewPosition(line, 1), AvaloniaEdit.Rendering.VisualYPosition.LineTop) - view.ScrollOffset;
        var origin = view.TranslatePoint(new Point(0, top.Y), primary.Editor);
        if (origin is not { } point || point.Y < 0 || point.Y > primary.Editor.Bounds.Height - 8)
        {
            _lightbulb.IsVisible = false;
            return;
        }

        Canvas.SetLeft(_lightbulb, Math.Max(0, point.X - 18));
        Canvas.SetTop(_lightbulb, point.Y);
        _lightbulb.IsVisible = true;
    }

    /// <summary>The tab closed: releases the editors and their language-service work.</summary>
    public void Close() => TearDown();

    private void Build()
    {
        if (_primary is not null)
        {
            return;
        }

        _primary = CreateEditor(primary: true);
        _editors.Children.Clear();
        _editors.RowDefinitions = new RowDefinitions("0,0,*");
        _editors.Children.Add(Row(_primary, 2, _lightbulb));
        _primary.Controller.LightbulbChanged += OnLightbulbChanged;
        _navigationBar.Enabled = Options.NavigationBar;
        _navigationBar.Attach(_primary.Controller);
        _services.Diagnostics.Changed += OnDiagnosticsChanged;
        _services.Options.PropertyChanged += OnOptionsChanged;
        _services.ProjectContextsChanged += OnProjectContextsChanged;
        _font.PropertyChanged += OnFontChanged;
        _document.Model.PropertyChanged += OnModelPropertyChanged;
        UpdateProjectContext();
        UpdateMarkdownPreview();
    }

    private void OnFontChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        foreach (var parts in new[] { _primary, _split }.OfType<EditorParts>())
        {
            parts.Editor.FontFamily = _font.Family;
            parts.Editor.FontSize = _font.Size * parts.Controller.Zoom;
        }
    }

    private void TearDown()
    {
        if (_primary is not { } primary)
        {
            return;
        }

        AvaloniaEditFocus.Release(this);
        _services.Options.PropertyChanged -= OnOptionsChanged;
        _services.ProjectContextsChanged -= OnProjectContextsChanged;
        _services.Diagnostics.Changed -= OnDiagnosticsChanged;
        _font.PropertyChanged -= OnFontChanged;
        _document.Model.PropertyChanged -= OnModelPropertyChanged;
        _markdown?.Release();
        _navigationBar.Detach();
        primary.Controller.LightbulbChanged -= OnLightbulbChanged;
        primary.ChangePeek.Release();
        _split?.ChangePeek.Release();
        primary.Controller.Dispose();
        _split?.Controller.Dispose();
        _peek?.Release();
        _peek = null;
        _lensResults?.Close();
        _lensResults = null;
        _lensReturnFocus = null;
        _primary = null;
        _split = null;
        _editors.Children.Clear();
    }

    private void OnDiagnosticsChanged(object? sender, string path)
    {
        // The ruler marks this file's problems: another file's (a background pass publishes every file's) leave it as it is.
        if (!SolutionPaths.Comparer.Equals(path, _document.Model.Path))
        {
            return;
        }

        Ui.Post(() =>
        {
            _primary?.Ruler.InvalidateProblems();
            _split?.Ruler.InvalidateProblems();
        });
    }

    private EditorParts CreateEditor(bool primary)
    {
        var editor = new CodeTextEditor
        {
            Padding = new Thickness(4, 2, 0, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        editor.FontFamily = _font.Family;
        editor.FontSize = _font.Size;
        editor.Bind(TextEditor.BackgroundProperty, this.GetResourceObservable("Shell.Editor.Background"));
        editor.Bind(TextEditor.ForegroundProperty, this.GetResourceObservable("Shell.Editor.Foreground"));
        editor.Bind(TextEditor.LineNumbersForegroundProperty, this.GetResourceObservable("Shell.Editor.LineNumbers"));

        // Outlining markers (M34a): the theme's muted glyph on the editor's background, brighter on hover (they were
        // white boxes in the dark themes).
        editor.Bind(AvaloniaEdit.Folding.FoldingMargin.FoldingMarkerBrushProperty, this.GetResourceObservable("Shell.Editor.Fold"));
        editor.Bind(AvaloniaEdit.Folding.FoldingMargin.FoldingMarkerBackgroundBrushProperty, this.GetResourceObservable("Shell.Editor.Background"));
        editor.Bind(AvaloniaEdit.Folding.FoldingMargin.SelectedFoldingMarkerBrushProperty, this.GetResourceObservable("Shell.Editor.Foreground"));
        editor.Bind(AvaloniaEdit.Folding.FoldingMargin.SelectedFoldingMarkerBackgroundBrushProperty, this.GetResourceObservable("Shell.Editor.Fold.Hover"));
        AutomationProperties.SetName(editor, _document.Model.Path);
        var controller = new CodeEditorController(editor, _document, _services, _hover, attach: primary, exceptionPopup: primary ? _exception : null);
        controller.ZoomChanged += (_, _) =>
        {
            editor.FontSize = _font.Size * controller.Zoom;
            _services.ShowMessage(Localizer.Format("msg.editor.zoom", "Zoom {0:P0}", controller.Zoom));
        };
        var minimap = new Minimap(editor, controller.Colorizer) { IsVisible = Options.Minimap };
        minimap.Bind(Minimap.ForegroundProperty, this.GetResourceObservable("Shell.Editor.Foreground"));
        var sticky = new StickyScroll(editor, () => controller.Insights.Symbols, () => controller.Folding) { Enabled = Options.StickyScroll };
        controller.Insights.SymbolsChanged += (_, _) => sticky.Update();
        sticky.LinesPinned += (_, lines) => controller.KeepTokens(lines);
        var ruler = new OverviewRuler(editor, _services, () => _document.Model.Path, () => controller.GitChanges, () => controller.Search) { IsVisible = Options.OverviewRuler };
        controller.Search.ResultsChanged += (_, _) => ruler.Invalidate();
        return new EditorParts(editor, controller, minimap, sticky, ruler, new ChangePeek(editor, controller, _services, _font));
    }

    private static Grid Row(EditorParts parts, int row, Control? overlay = null)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetRow(grid, row);
        grid.Children.Add(parts.Editor);
        grid.Children.Add(parts.Controller.PinLayer);
        grid.Children.Add(parts.ChangePeek.Layer); // over the room the editor keeps under the change's line
        if (overlay is not null)
        {
            grid.Children.Add(new Canvas { Children = { overlay }, IsHitTestVisible = true, ClipToBounds = true, Background = null });
        }

        // Quick Find in the editor's top right corner, over the text and its sticky lines.
        grid.Children.Add(parts.Controller.Search);

        Grid.SetColumn(parts.Ruler, 1);
        grid.Children.Add(parts.Ruler);
        Grid.SetColumn(parts.Minimap, 2);
        grid.Children.Add(parts.Minimap);
        return grid;
    }

    /// <summary>Shows or hides a second editor on the same document above this one (Window → Split).</summary>
    public void ToggleSplit()
    {
        if (_primary is not { } primary)
        {
            return;
        }

        if (_split is { } split)
        {
            _editors.Children.RemoveRange(1, _editors.Children.Count - 1);
            _editors.RowDefinitions = new RowDefinitions("0,0,*");
            split.ChangePeek.Release();
            split.Controller.Dispose();
            _split = null;
            primary.Editor.TextArea.Focus();
            return;
        }

        var parts = CreateEditor(primary: false);
        var editor = parts.Editor;
        _split = parts;
        _editors.RowDefinitions = new RowDefinitions("*,4,*");
        _editors.Children.Add(Row(parts, 0));
        var splitter = new GridSplitter { ResizeDirection = GridResizeDirection.Rows };
        Grid.SetRow(splitter, 1);
        _editors.Children.Add(splitter);
        editor.CaretOffset = primary.Editor.CaretOffset;
    }

    /// <summary>The editor options of the document's language.</summary>
    private EditorOptions Options => _services.Options.For(_document.Model.LanguageId);

    private void OnOptionsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        foreach (var parts in new[] { _primary, _split }.OfType<EditorParts>())
        {
            parts.Minimap.IsVisible = Options.Minimap;
            parts.Ruler.IsVisible = Options.OverviewRuler;
            parts.Sticky.Enabled = Options.StickyScroll;
            parts.Sticky.Update();
        }

        if (_primary is { } primary && _navigationBar.Enabled != Options.NavigationBar)
        {
            _navigationBar.Enabled = Options.NavigationBar;
            _navigationBar.Attach(primary.Controller);
        }
    }

    // ------------------------------------------------------------------ project context

    private void OnProjectContextsChanged(object? sender, EventArgs e) => Ui.Post(UpdateProjectContext);

    private void UpdateProjectContext()
    {
        var context = _services.ProjectContextOf(_document.Model);
        _contextBar.IsVisible = context is not null;
        if (context is null || (_context.Tag is ProjectContext shown && shown.ProjectPath == context.ProjectPath && shown.Active == context.Active
                                && shown.Frameworks.SequenceEqual(context.Frameworks)))
        {
            return; // none, or the same: a burst of project changes refilled every editor's list
        }

        _updatingContext = true;
        _context.ItemsSource = context.Frameworks.Select(f => $"{context.ProjectName} ({f})").ToList();
        _context.SelectedIndex = Math.Max(0, context.Frameworks.ToList().IndexOf(context.Active));
        _context.Tag = context;
        _updatingContext = false;
    }

    private void OnContextSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingContext || _context.Tag is not ProjectContext context || _context.SelectedIndex < 0)
        {
            return;
        }

        var framework = context.Frameworks[_context.SelectedIndex];
        if (framework != context.Active)
        {
            _ = _services.SetActiveFrameworkAsync(context.ProjectPath, framework);
        }
    }

    public void FocusPrimary() => _primary?.Editor.TextArea.Focus();
}
