using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Editor;

/// <summary>What Quick Find looks for.</summary>
public sealed record FindQuery(string Pattern, bool MatchCase, bool WholeWords, bool UseRegex);

/// <summary>
/// The matches of a <see cref="FindQuery"/> in a text, off the UI thread: at most a limit of them, whether there are more,
/// and the lines they're on (the overview ruler's marks). Whole words as AvaloniaEdit's search had them. The text is
/// matched as Find in Files matches it (<see cref="FindText"/>, #650): each <c>\r\n</c> as <c>\n</c>, so <c>\n</c>,
/// <c>\r\n</c>, <c>$</c> and <c>.</c> behave alike whatever the line endings; offsets are the text's own.
/// </summary>
internal static class FindSearch
{
    /// <summary>
    /// A search's matches (offsets and lengths in the text, in order), whether it stopped at the limit, their lines, and
    /// what each becomes when a replacement was asked for (in the text's line endings).
    /// </summary>
    internal sealed record Result(IReadOnlyList<(int Offset, int Length)> Matches, bool Capped, IReadOnlyList<int> Lines, IReadOnlyList<string>? Replacements = null);

    /// <summary>The query as a regular expression; throws <see cref="ArgumentException"/> for an invalid one.</summary>
    public static Regex RegexOf(FindQuery query, TimeSpan timeout) =>
        new(query.UseRegex ? FindText.Pattern(query.Pattern) : Regex.Escape(query.Pattern), RegexOptions.Multiline | RegexOptions.CultureInvariant | (query.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase), timeout);

    /// <summary>
    /// The matches of <paramref name="regex"/> in <paramref name="text"/> between <paramref name="start"/> and
    /// <paramref name="end"/>, up to <paramref name="max"/>; empty ones are skipped. Null when <paramref name="stop"/>
    /// says the search is no longer wanted. Their lines only when <paramref name="withLines"/> (counted from the start of
    /// the text, so not for a step from the middle of it); what each becomes with <paramref name="replace"/>.
    /// </summary>
    public static Result? Matches(string text, Regex regex, bool wholeWords, int max, Func<bool>? stop = null, int start = 0, int end = int.MaxValue, bool withLines = true, Func<Match, string>? replace = null)
    {
        var matches = new List<(int, int)>();
        var lines = new List<int>();
        var replacements = replace is null ? null : new List<string>();
        var found = FindText.Of(text);
        var source = wholeWords ? new StringTextSource(text) : null;
        var from = found.NormalizedOffset(start);
        var to = end == int.MaxValue ? int.MaxValue : found.NormalizedOffset(end);
        var line = 1;
        var counted = 0;
        var tried = 0;
        for (var match = regex.Match(found.Text, from); match.Success && match.Index + match.Length <= to; match = match.NextMatch())
        {
            // Every 256 regex matches, kept or not: with whole words or empty matches most may be skipped.
            if (stop is not null && (++tried & 255) == 0 && stop())
            {
                return null;
            }

            if (match.Length == 0)
            {
                continue;
            }

            var offset = found.OriginalOffset(match.Index);
            var length = found.OriginalOffset(match.Index + match.Length) - offset;
            if (source is not null && !(IsWordBorder(source, offset) && IsWordBorder(source, offset + length)))
            {
                continue;
            }

            if (matches.Count == max)
            {
                return new Result(matches, true, lines, replacements);
            }

            matches.Add((offset, length));
            replacements?.Add(found.ForFile(replace!(match)));
            if (!withLines)
            {
                continue;
            }

            line += LineBreaks(text, counted, offset);
            counted = offset;
            if (lines.Count == 0 || lines[^1] != line)
            {
                lines.Add(line);
            }
        }

        return new Result(matches, false, lines, replacements);
    }

    private static bool IsWordBorder(ITextSource text, int offset) =>
        TextUtilities.GetNextCaretPosition(text, offset - 1, LogicalDirection.Forward, CaretPositioningMode.WordBorder) == offset;

    /// <summary>The line breaks (\n, \r\n or a lone \r) in [<paramref name="from"/>, <paramref name="to"/>).</summary>
    private static int LineBreaks(string text, int from, int to)
    {
        var breaks = 0;
        for (var i = from; i < to; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
            {
                breaks++;
            }
        }

        return breaks;
    }
}

/// <summary>
/// Quick Find and Quick Replace over one editor (Ctrl+F, Ctrl+H), in its top right corner, laid out as the classic IDE's
/// find box: the replace toggle; the find box (the count, a clear button and the recent searches inside it), Find Next
/// with its menu of directions, and Close; the replace box (its recent replacements) with Replace Next and Replace All;
/// and the options, Match case, Match whole word, Use regular expressions, Preserve case and where to look. Its left edge
/// resizes it. What it searches for, its options, its scope and the histories are shared with every editor's box and
/// with Find and Replace (<see cref="FindOptionsState"/>). A scope of several files (the open documents, the project,
/// the solution) goes on to the next file with a match past the document's last one, and Replace All replaces in all of
/// them through Find and Replace's.
/// It replaces AvaloniaEdit's search panel, which searched the whole document on the UI thread at every key in the find
/// box and at every edit while open, with no limit: typing a letter of a common word into it froze the window for a
/// second in a large file (M56). Here a search runs off the UI thread over a snapshot of the text, a moment after the
/// last key or edit, and is dropped when the text or the query changed meanwhile; it highlights and counts at most
/// <see cref="MaxMatches"/> matches (then "20,000+"), and the highlights follow edits until the next search. Replace All
/// finds every match the same way and applies them as one undo step whose change handlers run once
/// (<see cref="DocumentEdits"/>). Enter and Shift+Enter go to the next and previous match, Escape closes it; F3 and
/// Shift+F3 are the editor's commands.
/// </summary>
public sealed class FindWidget : Border, IBackgroundRenderer
{
    /// <summary>The most matches highlighted and counted.</summary>
    public const int MaxMatches = 20_000;

    private static readonly TimeSpan s_searchTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan s_stepTimeout = TimeSpan.FromMilliseconds(250);
    private readonly TextEditor _editor;
    private readonly IEditorServices? _services;
    private readonly Func<string?> _path;
    private readonly FindOptionsState _state;
    private readonly TextBox _find;
    private readonly TextBox _replace;
    private readonly ToggleButton _matchCase;
    private readonly ToggleButton _wholeWords;
    private readonly ToggleButton _regex;
    private readonly ToggleButton _preserveCase;
    private readonly ToggleButton _replaceToggle;
    private readonly Button _findNext;
    private readonly Control[] _replaceRow;
    private readonly ComboBox _scope;
    private readonly TextBlock _status;
    private readonly Button _clear;
    private readonly UiDebouncer _searchSoon;
    private TextDocument? _document;
    private TextSegmentCollection<TextSegment> _results;

    /// <summary>The Selection scope's text: anchors that follow the edits, or null for the whole document.</summary>
    private (TextAnchor Start, TextAnchor End)? _selectionScope;

    /// <summary>Changes when a search starts or is cancelled: a search whose number is no longer it stops, and its results are dropped.</summary>
    private int _generation;
    private bool _searching;
    private bool _capped;
    private bool _selectFirst;
    private bool _syncing;
    private bool _backwards;
    private string? _error;
    private double? _dragFrom;
    private double _widthAtDrag;

    public FindWidget(TextEditor editor, IEditorServices? services = null, Func<string?>? path = null)
    {
        _editor = editor;
        _services = services;
        _path = path ?? (() => null);
        _state = services?.FindState ?? new FindOptionsState();
        _results = new TextSegmentCollection<TextSegment>();
        _searchSoon = new UiDebouncer(StartSearch, SearchDelay, SearchMaxDelay);
        Classes.Add("overlay");
        Classes.Add("findBox");
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 4, 22, 0);
        Padding = new Thickness(2, 4, 6, 4);
        Width = _state.BoxWidth;
        IsVisible = false;
        Cursor = new Cursor(StandardCursorType.Arrow);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        AutomationProperties.SetName(this, Localizer.Get("findWidget.find", "Find"));

        // The find box: what to find, with the count, Clear and the recent searches inside it.
        _status = new TextBlock { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0), MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _clear = InnerButton("close", Localizer.Get("findWidget.clear", "Clear"), () =>
        {
            SearchPattern = string.Empty;
            _find?.Focus();
        });
        var findHistory = InnerButton("chevron-down", Localizer.Get("findWidget.recentSearches", "Recent searches"), null);
        _find = new TextBox
        {
            Classes = { "findField" },
            Text = _state.Query,
            VerticalContentAlignment = VerticalAlignment.Center,
            PlaceholderText = Localizer.Get("findWidget.find", "Find"),
            InnerRightContent = new StackPanel { Orientation = Orientation.Horizontal, Children = { _status, _clear, findHistory } },
        };
        AutomationProperties.SetName(_find, Localizer.Get("findWidget.find", "Find"));
        HistoryMenu(findHistory, _state.QueryHistory, text => SearchPattern = text, Localizer.Get("findWidget.noRecentSearches", "No recent searches"));

        var replaceHistory = InnerButton("chevron-down", Localizer.Get("findWidget.recentReplacements", "Recent replacements"), null);
        _replace = new TextBox
        {
            Classes = { "findField" },
            Text = _state.ReplaceWith,
            VerticalContentAlignment = VerticalAlignment.Center,
            PlaceholderText = Localizer.Get("findWidget.replace", "Replace"),
            InnerRightContent = replaceHistory,
        };
        AutomationProperties.SetName(_replace, Localizer.Get("findWidget.replace", "Replace"));
        HistoryMenu(replaceHistory, _state.ReplaceHistory, text => ReplacePattern = text, Localizer.Get("findWidget.noRecentReplacements", "No recent replacements"));

        _matchCase = Toggle("Ab", Localizer.Get("findWidget.matchCase", "Match case"), underline: false);
        _wholeWords = Toggle("ab", Localizer.Get("findWidget.matchWholeWord", "Match whole word"), underline: true);
        _regex = Toggle(".*", Localizer.Get("findWidget.useRegularExpressions", "Use regular expressions"), underline: false);
        _preserveCase = Toggle("AB", Localizer.Get("findWidget.preserveCase", "Preserve case"), underline: false);
        _matchCase.IsChecked = _state.MatchCase;
        _wholeWords.IsChecked = _state.WholeWord;
        _regex.IsChecked = _state.UseRegex;
        _preserveCase.IsChecked = _state.PreserveCase;

        _replaceToggle = new ToggleButton { Classes = { "toolbar" }, Content = new Icon { Kind = "chevron-down" }, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 2, 0) };
        ToolTip.SetTip(_replaceToggle, Localizer.Get("findWidget.toggleReplace", "Toggle Replace"));
        AutomationProperties.SetName(_replaceToggle, Localizer.Get("findWidget.toggleReplace", "Toggle Replace"));

        // Find Next, and its menu of directions: the arrow goes the way last picked.
        _findNext = Button("arrow-right", Localizer.Get("findWidget.nextMatch", "Next Match (Enter)"), () => Find(_backwards));
        var directions = Button("chevron-down", Localizer.Get("findWidget.findOptions", "Find Next or Previous"), () => { });
        directions.Padding = new Thickness(1, 0);
        directions.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Items =
            {
                Item(Localizer.Get("findWidget.findNext", "Find Next"), "F3", () => SetDirection(backwards: false)),
                Item(Localizer.Get("findWidget.findPrevious", "Find Previous"), "Shift+F3", () => SetDirection(backwards: true)),
            },
        };
        var close = Button("close", Localizer.Get("findWidget.close", "Close (Escape)"), Close);

        var replaceNext = Button("replace-next", Localizer.Get("findWidget.replaceNext", "Replace (Alt+R)"), ReplaceNext);
        var replaceAll = Button("replace-all", Localizer.Get("findWidget.replaceAll", "Replace All (Alt+A)"), ReplaceAll);

        // Where to look: the scopes, named in the interface's language.
        _scope = new ComboBox
        {
            Classes = { "findScope" },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(6, 0, 0, 0),
            ItemTemplate = new FuncDataTemplate<string>((scope, _) => new TextBlock { Text = ScopeLabel(scope), TextTrimming = TextTrimming.CharacterEllipsis }),
        };
        ToolTip.SetTip(_scope, Localizer.Get("findWidget.lookIn", "Look in"));
        AutomationProperties.SetName(_scope, Localizer.Get("findWidget.lookIn", "Look in"));
        RefreshScopes();

        var options = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        var toggles = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1, Children = { _matchCase, _wholeWords, _regex, _preserveCase } };
        DockPanel.SetDock(toggles, Avalonia.Controls.Dock.Left);
        options.Children.Add(toggles);
        options.Children.Add(_scope);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        void Put(Control control, int row, int column, int span = 1)
        {
            Grid.SetRow(control, row);
            Grid.SetColumn(control, column);
            Grid.SetColumnSpan(control, span);
            grid.Children.Add(control);
        }

        Put(_find, 0, 0);
        Put(_findNext, 0, 1);
        Put(directions, 0, 2);
        Put(close, 0, 3);
        _replace.Margin = new Thickness(0, 4, 0, 0);
        replaceNext.Margin = replaceAll.Margin = new Thickness(0, 4, 0, 0);
        Put(_replace, 1, 0);
        Put(replaceNext, 1, 1);
        Put(replaceAll, 1, 2);
        Put(options, 2, 0);
        _replaceRow = [_replace, replaceNext, replaceAll, _preserveCase];
        foreach (var control in _replaceRow)
        {
            control.IsVisible = false;
        }

        // The grip: the left edge drags the box wider or narrower (its width is kept), with the dots at its bottom.
        var grip = new Border
        {
            Width = 6,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
            Margin = new Thickness(-2, -4, 0, -4),
            Child = new Avalonia.Controls.Shapes.Path
            {
                Classes = { "findGrip" },
                Data = Geometry.Parse("M1,0 h1.2 v1.2 h-1.2 Z M1,3 h1.2 v1.2 h-1.2 Z M3.5,1.5 h1.2 v1.2 h-1.2 Z M3.5,4.5 h1.2 v1.2 h-1.2 Z"),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 3),
            },
        };
        ToolTip.SetTip(grip, Localizer.Get("findWidget.resize", "Drag to resize"));
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed && Parent is Visual parent)
            {
                _dragFrom = e.GetPosition(parent).X;
                _widthAtDrag = Bounds.Width;
                e.Pointer.Capture(grip);
                e.Handled = true;
            }
        };
        grip.PointerMoved += (_, e) =>
        {
            if (_dragFrom is { } from && Parent is Visual parent)
            {
                var widest = Math.Max(280, parent.Bounds.Width - Margin.Right - 40);
                Width = Math.Clamp(_widthAtDrag + from - e.GetPosition(parent).X, 280, widest);
            }
        };
        grip.PointerReleased += (_, e) =>
        {
            if (_dragFrom is not null)
            {
                _dragFrom = null;
                e.Pointer.Capture(null);
                _state.BoxWidth = Width;
            }
        };

        var layout = new DockPanel();
        DockPanel.SetDock(grip, Avalonia.Controls.Dock.Left);
        DockPanel.SetDock(_replaceToggle, Avalonia.Controls.Dock.Left);
        layout.Children.Add(grip);
        layout.Children.Add(_replaceToggle);
        layout.Children.Add(grid);
        Child = layout;

        // The text's property, not TextChanged, which Avalonia raises later: the shared state follows each change at once.
        _find.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                _clear.IsVisible = SearchPattern.Length > 0;
                Share(() => _state.Query = SearchPattern);
            }
        };
        _clear.IsVisible = SearchPattern.Length > 0;
        _replace.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                Share(() => _state.ReplaceWith = ReplacePattern);
            }
        };
        _matchCase.IsCheckedChanged += (_, _) => Share(() => _state.MatchCase = MatchCase);
        _wholeWords.IsCheckedChanged += (_, _) => Share(() => _state.WholeWord = WholeWords);
        _regex.IsCheckedChanged += (_, _) => Share(() => _state.UseRegex = UseRegex);
        _preserveCase.IsCheckedChanged += (_, _) => Share(() => _state.PreserveCase = PreserveCase);
        _scope.SelectionChanged += (_, _) =>
        {
            if (_scope.SelectedItem is string scope)
            {
                Share(() => _state.LookIn = scope);
            }
        };
        _replaceToggle.IsCheckedChanged += (_, _) => IsReplaceMode = _replaceToggle.IsChecked == true;
        _state.PropertyChanged += OnStateChanged;
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        editor.TextArea.DocumentChanged += OnDocumentReplaced;
        Attach(editor.Document);
    }

    /// <summary>Styled as the shell's floating surfaces (<c>Border.overlay</c>): a subclass doesn't match a type's selector.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>Whether the widget shows (and searches).</summary>
    public bool IsOpen { get; private set; }

    public string SearchPattern
    {
        get => _find.Text ?? string.Empty;
        set => _find.Text = value;
    }

    public bool MatchCase
    {
        get => _matchCase.IsChecked == true;
        set => _matchCase.IsChecked = value;
    }

    public bool WholeWords
    {
        get => _wholeWords.IsChecked == true;
        set => _wholeWords.IsChecked = value;
    }

    public bool UseRegex
    {
        get => _regex.IsChecked == true;
        set => _regex.IsChecked = value;
    }

    /// <summary>A replacement takes the case of the match it replaces.</summary>
    public bool PreserveCase
    {
        get => _preserveCase.IsChecked == true;
        set => _preserveCase.IsChecked = value;
    }

    /// <summary>Where to look: one of <see cref="FindScopes"/> (or a folder), shared with Find and Replace.</summary>
    public string Scope
    {
        get => _state.LookIn;
        set => _state.LookIn = value;
    }

    /// <summary>The scopes the box offers now.</summary>
    public IReadOnlyList<string> Scopes => _scope.ItemsSource as IReadOnlyList<string> ?? [];

    /// <summary>The replace row shows (never in a read-only editor).</summary>
    public bool IsReplaceMode
    {
        get => _replace.IsVisible;
        set
        {
            var replace = value && !_editor.IsReadOnly;
            foreach (var control in _replaceRow)
            {
                control.IsVisible = replace;
            }

            _replaceToggle.IsChecked = replace;
            ((Icon)_replaceToggle.Content!).Kind = replace ? "chevron-up" : "chevron-down";
        }
    }

    public string ReplacePattern
    {
        get => _replace.Text ?? string.Empty;
        set => _replace.Text = value;
    }

    /// <summary>Whether the arrow beside the find box finds the previous match (its menu's last choice).</summary>
    public bool FindsBackwards => _backwards;

    /// <summary>The matches highlighted and counted (at most <see cref="MaxMatches"/>).</summary>
    public int MatchCount => _results.Count;

    /// <summary>Whether there are more matches than <see cref="MaxMatches"/>.</summary>
    public bool IsCapped => _capped;

    /// <summary>Changes when a search's results replace the last ones (the overview ruler redraws its marks).</summary>
    public int ResultsVersion { get; private set; }

    /// <summary>The lines of the matches when they were found (the overview ruler's marks).</summary>
    public IReadOnlyList<int> MatchLines { get; private set; } = [];

    /// <summary>A search waits for its moment or runs (tests).</summary>
    internal bool IsSearching => _searchSoon.IsPending || _searching;

    /// <summary>The searches run (tests: one per pause in typing, not one per key or edit).</summary>
    /// <summary>A search starts this long after the last key or edit, and at least this often while they keep coming.</summary>
    internal static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(100), SearchMaxDelay = TimeSpan.FromMilliseconds(500);

    internal int SearchesRun { get; private set; }

    /// <summary>The last searches' patterns and starts (<see cref="System.Diagnostics.Stopwatch"/> timestamps; tests say
    /// when each ran next to the keys, for a count above its bound: Windows CI, run 43807637976).</summary>
    internal List<(string Pattern, long Started)> SearchLog { get; } = [];

    /// <summary>The matches found by steps past the counted ones (tests: a step back finds those near the caret, not all).</summary>
    internal long MatchesStepped { get; private set; }

    /// <summary>What the status shows: the match count, the current match, or why there are none.</summary>
    internal string Status => _status.Text ?? string.Empty;

    /// <summary>Raised when a search's results arrive.</summary>
    public event EventHandler? ResultsChanged;

    public KnownLayer Layer => KnownLayer.Background;

    private TextArea Area => _editor.TextArea;

    private bool IsWide => _services is not null && FindScopes.IsWide(_state.LookIn);

    /// <summary>A scope's name in the interface's language (a folder's path as it is).</summary>
    public static string ScopeLabel(string scope)
    {
        if (FindScopes.IsCurrentDirectory(scope, out var folder))
        {
            return Localizer.Format("findWidget.scopeCurrentDirectory", "Current directory ({0})", folder);
        }

        return scope switch
        {
            FindScopes.CurrentDocument => Localizer.Get("findWidget.scopeCurrentDocument", "Current document"),
            FindScopes.Selection => Localizer.Get("findWidget.scopeSelection", "Selection"),
            FindScopes.OpenDocuments => Localizer.Get("findWidget.scopeOpenDocuments", "All open documents"),
            FindScopes.CurrentProject => Localizer.Get("findWidget.scopeCurrentProject", "Current project"),
            FindScopes.EntireSolution => Localizer.Get("findWidget.scopeEntireSolution", "Entire solution"),
            FindScopes.EntireWorkspace => Localizer.Get("findWidget.scopeEntireWorkspace", "Entire workspace"),
            _ => scope,
        };
    }

    private static ToggleButton Toggle(string text, string tip, bool underline)
    {
        var label = new TextBlock { Text = text, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        if (underline)
        {
            label.TextDecorations = TextDecorations.Underline;
        }

        var toggle = new ToggleButton { Classes = { "toolbar" }, Content = label, Padding = new Thickness(5, 0), MinWidth = 24 };
        ToolTip.SetTip(toggle, tip);
        AutomationProperties.SetName(toggle, tip);
        return toggle;
    }

    private static Button Button(string icon, string tip, Action action)
    {
        var button = new Button { Classes = { "toolbar" }, Content = new Icon { Kind = icon }, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>A small button inside a box (Clear, the history's chevron); it doesn't take the focus from the box.</summary>
    private static Button InnerButton(string icon, string tip, Action? action)
    {
        var button = new Button { Classes = { "toolbar", "findInner" }, Content = new Icon { Kind = icon }, Padding = new Thickness(2), Focusable = false, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(button, tip);
        AutomationProperties.SetName(button, tip);
        if (action is not null)
        {
            button.Click += (_, _) => action();
        }

        return button;
    }

    private static MenuItem Item(string header, string gesture, Action action)
    {
        var item = new MenuItem { Header = header, InputGesture = KeyGesture.Parse(gesture) };
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>A box's recent entries, listed by its chevron when clicked (newest first); picking one puts it in the box.</summary>
    private static void HistoryMenu(Button button, System.Collections.ObjectModel.ObservableCollection<string> history, Action<string> pick, string empty)
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            foreach (var entry in history)
            {
                var item = new MenuItem { Header = entry.Length > 80 ? entry[..80] + "…" : entry };
                item.Click += (_, _) => pick(entry);
                flyout.Items.Add(item);
            }

            if (history.Count == 0)
            {
                flyout.Items.Add(new MenuItem { Header = empty, IsEnabled = false });
            }
        };
        button.Flyout = flyout;
    }

    /// <summary>Puts a control's change into the shared state (not while the state is being shown in the controls).</summary>
    private void Share(Action change)
    {
        if (!_syncing)
        {
            change();
        }
    }

    /// <summary>The shared state changed (in this box, another editor's or Find and Replace): the controls follow it, and the search.</summary>
    private void OnStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        _syncing = true;
        try
        {
            switch (e.PropertyName)
            {
                case nameof(FindOptionsState.Query) when SearchPattern != _state.Query:
                    SearchPattern = _state.Query;
                    break;
                case nameof(FindOptionsState.ReplaceWith) when ReplacePattern != _state.ReplaceWith:
                    ReplacePattern = _state.ReplaceWith;
                    break;
                case nameof(FindOptionsState.MatchCase):
                    MatchCase = _state.MatchCase;
                    break;
                case nameof(FindOptionsState.WholeWord):
                    WholeWords = _state.WholeWord;
                    break;
                case nameof(FindOptionsState.UseRegex):
                    UseRegex = _state.UseRegex;
                    break;
                case nameof(FindOptionsState.PreserveCase):
                    PreserveCase = _state.PreserveCase;
                    break;
                case nameof(FindOptionsState.BoxWidth):
                    Width = _state.BoxWidth;
                    break;
                case nameof(FindOptionsState.LookIn):
                    ShowScope();
                    break;
            }
        }
        finally
        {
            _syncing = false;
        }

        switch (e.PropertyName)
        {
            case nameof(FindOptionsState.Query) or nameof(FindOptionsState.MatchCase) or nameof(FindOptionsState.WholeWord) or nameof(FindOptionsState.UseRegex):
                QueryChanged();
                break;
            case nameof(FindOptionsState.LookIn):
                if (_state.LookIn == FindScopes.Selection && _selectionScope is null)
                {
                    UseSelectionAsScope();
                }

                QueryChanged();
                break;
            case nameof(FindOptionsState.ReplaceWith) or nameof(FindOptionsState.PreserveCase):
                break;
        }
    }

    /// <summary>The scopes, as the workspace has them now, with the shared one selected.</summary>
    private void RefreshScopes()
    {
        List<string> scopes = [.. _services?.FindBoxScopes ?? [FindScopes.Selection, FindScopes.CurrentDocument]];
        if (!scopes.Contains(_state.LookIn, StringComparer.Ordinal))
        {
            scopes.Add(_state.LookIn);
        }

        if (_scope.ItemsSource is not IReadOnlyList<string> shown || !shown.SequenceEqual(scopes, StringComparer.Ordinal))
        {
            _syncing = true;
            try
            {
                _scope.ItemsSource = scopes;
            }
            finally
            {
                _syncing = false;
            }
        }

        ShowScope();
    }

    private void ShowScope()
    {
        if (Scopes.Contains(_state.LookIn, StringComparer.Ordinal))
        {
            var syncing = _syncing;
            _syncing = true;
            try
            {
                _scope.SelectedItem = _state.LookIn;
            }
            finally
            {
                _syncing = syncing;
            }
        }
        else
        {
            RefreshScopes();
        }
    }

    /// <summary>The Selection scope becomes the selected text (or the whole document without one).</summary>
    public void UseSelectionAsScope()
    {
        if (_document is { } document && Area.Selection.SurroundingSegment is { Length: > 0 } selected)
        {
            var start = document.CreateAnchor(selected.Offset);
            var end = document.CreateAnchor(selected.EndOffset);
            start.MovementType = AnchorMovementType.AfterInsertion;
            end.MovementType = AnchorMovementType.BeforeInsertion;
            _selectionScope = (start, end);
        }
        else
        {
            _selectionScope = null;
        }

        if (_state.LookIn != FindScopes.Selection)
        {
            _state.LookIn = FindScopes.Selection; // searches again
        }
        else
        {
            QueryChanged();
        }
    }

    /// <summary>Where a search of the document looks: the Selection scope's text, or all of it.</summary>
    private (int Start, int End) Range()
    {
        if (_state.LookIn == FindScopes.Selection && _selectionScope is { } scope && !scope.Start.IsDeleted && !scope.End.IsDeleted && scope.End.Offset > scope.Start.Offset)
        {
            return (scope.Start.Offset, scope.End.Offset);
        }

        return (0, _document?.TextLength ?? 0);
    }

    private void SetDirection(bool backwards)
    {
        _backwards = backwards;
        ((Icon)_findNext.Content!).Kind = backwards ? "arrow-left" : "arrow-right";
        var tip = backwards ? Localizer.Get("findWidget.previousMatch", "Previous Match (Shift+Enter)") : Localizer.Get("findWidget.nextMatch", "Next Match (Enter)");
        ToolTip.SetTip(_findNext, tip);
        AutomationProperties.SetName(_findNext, tip);
        Find(backwards);
    }

    private void Find(bool backwards)
    {
        Remember(replacement: false);
        if (backwards)
        {
            FindPrevious();
        }
        else
        {
            FindNext();
        }
    }

    public void Open()
    {
        if (IsOpen)
        {
            return;
        }

        IsOpen = true;
        IsVisible = true;
        RefreshScopes();
        Area.TextView.BackgroundRenderers.Add(this);
        if (SearchPattern.Length > 0)
        {
            _selectFirst = false;
            StartSearch();
        }
    }

    public void Close() => Hide(focusText: true);

    private void Hide(bool focusText)
    {
        if (!IsOpen)
        {
            return;
        }

        IsOpen = false;
        IsVisible = false;
        Area.TextView.BackgroundRenderers.Remove(this);
        CancelSearch();
        ClearResults();
        if (focusText)
        {
            Area.Focus();
        }
    }

    /// <summary>Focuses the find box with its text selected.</summary>
    public void Reactivate()
    {
        void FocusFind()
        {
            _find.Focus();
            _find.SelectAll();
        }

        FocusFind();
        Dispatcher.UIThread.Post(FocusFind, DispatcherPriority.Input); // just shown, it may not take the focus before it's laid out
    }

    /// <summary>Stops following the editor (it's closing) and the shared state.</summary>
    public void Detach()
    {
        Hide(focusText: false);
        _state.PropertyChanged -= OnStateChanged;
        _editor.TextArea.DocumentChanged -= OnDocumentReplaced;
        Attach(null);
    }

    /// <summary>Remembers what was searched for and what replaced it, in the shared histories.</summary>
    private void Remember(bool replacement)
    {
        FindOptionsState.Remember(_state.QueryHistory, SearchPattern);
        if (replacement)
        {
            FindOptionsState.Remember(_state.ReplaceHistory, ReplacePattern);
        }
    }

    // ------------------------------------------------------------------ searching

    private void QueryChanged()
    {
        _selectFirst = true;
        if (!IsOpen)
        {
            return;
        }

        CancelSearch(); // an older query's matches never show
        if (SearchPattern.Length == 0)
        {
            ClearResults();
            return;
        }

        _searchSoon.Request();
    }

    private void OnTextChanged(object? sender, EventArgs e)
    {
        _selectFirst = false; // typing in the text: a search that ends meanwhile doesn't select a match the next key would replace
        if (IsOpen && SearchPattern.Length > 0)
        {
            CancelSearch(); // a search of the text before the edit stops; its matches would be dropped
            _searchSoon.Request(); // the highlights follow the edit meanwhile
        }
    }

    private void OnDocumentReplaced(object? sender, EventArgs e)
    {
        Attach(Area.Document);
        if (IsOpen && SearchPattern.Length > 0)
        {
            _searchSoon.Request();
        }
    }

    private void Attach(TextDocument? document)
    {
        if (_document is not null)
        {
            _document.TextChanged -= OnTextChanged;
        }

        _document = document;
        _results = document is null ? new TextSegmentCollection<TextSegment>() : new TextSegmentCollection<TextSegment>(document);
        if (document is not null)
        {
            document.TextChanged += OnTextChanged;
        }
    }

    private void CancelSearch()
    {
        Interlocked.Increment(ref _generation);
        _searching = false;
    }

    private void StartSearch() => _ = SearchAsync();

    private async Task SearchAsync()
    {
        CancelSearch();
        if (!IsOpen || _document is not { } document || SearchPattern.Length == 0)
        {
            return;
        }

        var generation = Volatile.Read(ref _generation);
        var query = new FindQuery(SearchPattern, MatchCase, WholeWords, UseRegex);
        var version = document.Version;
        var snapshot = document.CreateSnapshot();
        var caret = Area.Caret.Offset;
        var selected = Area.Selection.Length;
        var (start, end) = Range();
        _searching = true;
        SearchesRun++;
        SearchLog.Add((SearchPattern, System.Diagnostics.Stopwatch.GetTimestamp()));
        if (SearchLog.Count > 32)
        {
            SearchLog.RemoveAt(0);
        }

        var (result, error) = await Task.Run(() => Search(snapshot, query, MaxMatches, () => Volatile.Read(ref _generation) != generation, start, end)).ConfigureAwait(true);
        if (generation != Volatile.Read(ref _generation) || !ReferenceEquals(version, _document?.Version))
        {
            return; // the query or the text changed meanwhile: a newer search follows
        }

        _searching = false;
        _error = error;
        Apply(result);
        // The first match is selected for a query typed into the widget, while it's still there: not once the text was
        // clicked or typed in, or the caret moved, meanwhile.
        if (_selectFirst && result is { Matches.Count: > 0 } && IsKeyboardFocusWithin && Area.Caret.Offset == caret && Area.Selection.Length == selected)
        {
            _selectFirst = false;
            FindNext(Math.Max(caret - selected, 0));
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsKeyboardFocusWithinProperty && !IsKeyboardFocusWithin)
        {
            _selectFirst = false; // the focus went back to the text (or elsewhere): a search ending later moves nothing
        }
    }

    /// <summary>A search over a snapshot, off the UI thread: its matches, or why there are none.</summary>
    private static (FindSearch.Result? Result, string? Error) Search(ITextSource snapshot, FindQuery query, int max, Func<bool>? stop, int start, int end, Func<Match, string>? replace = null)
    {
        try
        {
            return (FindSearch.Matches(snapshot.Text, FindSearch.RegexOf(query, s_searchTimeout), query.WholeWords, max, stop, start, end, replace: replace), null);
        }
        catch (ArgumentException)
        {
            return (null, Localizer.Get("findWidget.invalidPattern", "Invalid regular expression"));
        }
        catch (RegexMatchTimeoutException)
        {
            return (null, Localizer.Get("findWidget.tooSlow", "The expression takes too long"));
        }
    }

    /// <summary>
    /// Makes a search's matches the highlighted ones: the ones already there (moved by the edits since) stay, so a search
    /// after an edit changes a few segments, not all of them.
    /// </summary>
    private void Apply(FindSearch.Result? result)
    {
        var matches = result?.Matches ?? [];
        var stale = new List<TextSegment>();
        var index = 0;
        foreach (var segment in _results)
        {
            while (index < matches.Count && matches[index].Offset < segment.StartOffset)
            {
                index++;
            }

            if (index < matches.Count && matches[index] == (segment.StartOffset, segment.Length))
            {
                index++;
            }
            else
            {
                stale.Add(segment);
            }
        }

        foreach (var segment in stale)
        {
            _results.Remove(segment);
        }

        if (_results.Count < matches.Count)
        {
            var kept = new HashSet<int>(_results.Select(s => s.StartOffset));
            foreach (var (offset, length) in matches)
            {
                if (!kept.Contains(offset))
                {
                    _results.Add(new TextSegment { StartOffset = offset, Length = length });
                }
            }
        }

        _capped = result?.Capped == true;
        MatchLines = result?.Lines ?? [];
        ResultsVersion++;
        UpdateStatus();
        Area.TextView.InvalidateLayer(KnownLayer.Selection);
        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ClearResults()
    {
        _results.Clear();
        _capped = false;
        _error = null;
        MatchLines = [];
        ResultsVersion++;
        UpdateStatus();
        Area.TextView.InvalidateLayer(KnownLayer.Selection);
        ResultsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateStatus()
    {
        var count = _results.Count;
        if (SearchPattern.Length == 0)
        {
            _status.Text = string.Empty;
            return;
        }

        if (_error is { } error)
        {
            _status.Text = error;
            return;
        }

        var current = CurrentIndex();
        _status.Text = (count, current, _capped) switch
        {
            (0, _, _) => Localizer.Get("findWidget.noMatches", "No matches found"),
            (_, >= 0, false) => Localizer.Format("findWidget.matchOf", "{0:N0} of {1:N0}", current + 1, count),
            (_, >= 0, true) => Localizer.Format("findWidget.matchOfCapped", "{0:N0} of {1:N0}+", current + 1, count),
            (1, _, _) => Localizer.Get("findWidget.oneMatch", "1 match"),
            (_, _, false) => Localizer.Format("findWidget.matches", "{0:N0} matches", count),
            _ => Localizer.Format("findWidget.matchesCapped", "{0:N0}+ matches", count),
        };
    }

    /// <summary>The selected match's place among the matches, or -1.</summary>
    private int CurrentIndex()
    {
        var selection = Area.Selection;
        if (selection.IsEmpty || selection.SurroundingSegment is not { } selected)
        {
            return -1;
        }

        var index = 0;
        foreach (var segment in _results)
        {
            if (segment.StartOffset == selected.Offset && segment.Length == selected.Length)
            {
                return index;
            }

            if (segment.StartOffset > selected.Offset)
            {
                return -1;
            }

            index++;
        }

        return -1;
    }

    // ------------------------------------------------------------------ moving between matches

    /// <summary>Selects the next match after the caret (or <paramref name="startOffset"/>), wrapping around.</summary>
    /// <remarks>With a scope of several files, past the document's last match it goes on to the next file with one.</remarks>
    public void FindNext(int startOffset = -1)
    {
        var from = startOffset == -1 ? Area.Caret.Offset : startOffset;
        var next = NextAfter(from) ?? (_capped && LastResult() is { } last && from >= last.EndOffset ? Beyond(from) : null);
        if (next is null && IsWide && startOffset == -1)
        {
            _ = OtherFileAsync(backwards: false);
            return;
        }

        if ((next ?? First()) is { } match)
        {
            Select(match.Offset, match.Length);
        }
    }

    /// <summary>The next file of the scope with a match, or around this document when none has one.</summary>
    private async Task OtherFileAsync(bool backwards)
    {
        if (await _services!.FindInScopeAsync(_path(), backwards, IsKeyboardFocusWithin).ConfigureAwait(true))
        {
            return;
        }

        var wrap = backwards ? (LastResult() is { } last ? (last.StartOffset, last.Length) : ((int, int)?)null) : First();
        if (wrap is { } match)
        {
            Select(match.Item1, match.Item2);
        }
    }

    /// <summary>Selects the match before the selection, wrapping around.</summary>
    public void FindPrevious()
    {
        var before = Math.Max(Area.Caret.Offset - Area.Selection.Length, 0);
        (int Offset, int Length)? previous = null;
        if (_capped && LastResult() is { } last && before > last.EndOffset)
        {
            previous = Before(last.EndOffset, before) ?? (last.StartOffset, last.Length);
        }

        previous ??= PreviousBefore(before);
        if (previous is null && IsWide)
        {
            _ = OtherFileAsync(backwards: true);
            return;
        }

        previous ??= LastResult() is { } wrap ? (wrap.StartOffset, wrap.Length) : null;
        if (previous is { } match)
        {
            Select(match.Offset, match.Length);
        }
    }

    private (int Offset, int Length)? NextAfter(int offset)
    {
        for (var segment = _results.FindFirstSegmentWithStartAfter(offset); segment is not null; segment = _results.GetNextSegment(segment))
        {
            if (segment.Length > 0)
            {
                return (segment.StartOffset, segment.Length);
            }
        }

        return null;
    }

    private (int Offset, int Length)? First() => NextAfter(0);

    private (int Offset, int Length)? PreviousBefore(int offset)
    {
        var segment = _results.FindFirstSegmentWithStartAfter(offset);
        for (segment = segment is null ? _results.LastSegment : _results.GetPreviousSegment(segment); segment is not null; segment = _results.GetPreviousSegment(segment))
        {
            if (segment.Length > 0 && segment.StartOffset < offset)
            {
                return (segment.StartOffset, segment.Length);
            }
        }

        return null;
    }

    private TextSegment? LastResult()
    {
        for (var segment = _results.LastSegment; segment is not null; segment = _results.GetPreviousSegment(segment))
        {
            if (segment.Length > 0)
            {
                return segment;
            }
        }

        return null;
    }

    /// <summary>Past the matches counted (there were more): the next one after <paramref name="offset"/>, searched now.</summary>
    private (int Offset, int Length)? Beyond(int offset) => Step(offset, int.MaxValue, last: false);

    /// <summary>
    /// Past the matches counted: the last one in [<paramref name="from"/>, <paramref name="to"/>), searched now backwards,
    /// in windows ending at <paramref name="to"/> that double until one has a match: the cost is the text between the
    /// match and the caret, not every match from the last counted one (a search from it collected 180,000 on the UI
    /// thread). A window starts at a character, not at a match's end: a regex whose matches can start inside one another
    /// may find a shorter match at a window's start than a search from the top would.
    /// </summary>
    private (int Offset, int Length)? Before(int from, int to)
    {
        for (var size = 4096; ; size = (int)Math.Min(size * 2L, int.MaxValue))
        {
            var start = Math.Max(from, to - size);
            var found = Step(start, to, last: true);
            if (found is not null || start == from)
            {
                return found;
            }
        }
    }

    private (int Offset, int Length)? Step(int from, int to, bool last)
    {
        if (_document is not { } document)
        {
            return null;
        }

        try
        {
            var regex = FindSearch.RegexOf(new FindQuery(SearchPattern, MatchCase, WholeWords, UseRegex), s_stepTimeout);
            var (start, end) = Range();
            var found = FindSearch.Matches(document.Text, regex, WholeWords, last ? int.MaxValue : 1, start: Math.Clamp(from, start, end), end: Math.Min(to, end), withLines: false)!.Matches;
            MatchesStepped += found.Count;
            return found.Count == 0 ? null : last ? found[^1] : found[0];
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            return null;
        }
    }

    /// <summary>Selects a match as AvaloniaEdit's search did: the caret at its end, scrolled into view below the widget.</summary>
    private void Select(int offset, int length)
    {
        Area.Caret.Offset = offset + length;
        Area.Selection = Selection.Create(Area, offset, offset + length);
        Area.Caret.BringCaretToView(Bounds.Height + Area.TextView.DefaultLineHeight);
        Area.Caret.Show();
        UpdateStatus();
    }

    // ------------------------------------------------------------------ replacing

    /// <summary>Replaces the selected match (or the next one) and goes to the next.</summary>
    public void ReplaceNext()
    {
        if (!IsReplaceMode || _editor.IsReadOnly)
        {
            return;
        }

        var start = Math.Max(Area.Caret.Offset - Area.Selection.Length, 0);
        if (!IsMatchSelected())
        {
            FindNext(start);
            return;
        }

        Remember(replacement: true);
        Area.Selection.ReplaceSelectionWithText(ReplacementOfSelection());
        FindNext();
    }

    /// <summary>Whether the selection is a match: a counted one, or one past them (searched now).</summary>
    private bool IsMatchSelected()
    {
        if (Area.Selection.SurroundingSegment is not { Length: > 0 } selected)
        {
            return false;
        }

        if (NextAfter(selected.Offset) is { } match && match == (selected.Offset, selected.Length))
        {
            return true;
        }

        return _capped && LastResult() is { } last && selected.Offset >= last.EndOffset
            && Step(selected.Offset, selected.EndOffset, last: false) == (selected.Offset, selected.Length);
    }

    /// <summary>What the selected match becomes: the replace box's text, with a regular expression's groups and the match's case.</summary>
    private string ReplacementOfSelection()
    {
        if (_document is not { } document || Area.Selection.SurroundingSegment is not { Length: > 0 } selected)
        {
            return ReplacePattern;
        }

        try
        {
            var regex = FindSearch.RegexOf(new FindQuery(SearchPattern, MatchCase, WholeWords, UseRegex), s_stepTimeout);
            var found = FindSearch.Matches(document.Text, regex, WholeWords, 1, start: selected.Offset, end: selected.EndOffset, withLines: false, replace: Replacer());
            return found is { Replacements: [var replacement] } && found.Matches[0] == (selected.Offset, selected.Length) ? replacement : ReplacePattern;
        }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
        {
            return ReplacePattern;
        }
    }

    /// <summary>What a match becomes (the box's options as they are now, for a search off the UI thread).</summary>
    private Func<Match, string> Replacer()
    {
        var pattern = ReplacePattern;
        var regex = UseRegex;
        var preserve = PreserveCase;
        return match =>
        {
            var replacement = regex ? match.Result(pattern) : pattern;
            return preserve ? CasePreserving.Apply(match.Value, replacement) : replacement;
        };
    }

    public void ReplaceAll() => _ = ReplaceAllAsync();

    /// <summary>
    /// Replaces every match, not only the ones counted: found off the UI thread over a snapshot (again if the text changed
    /// meanwhile), applied as one undo step.
    /// </summary>
    public async Task ReplaceAllAsync()
    {
        if (!IsReplaceMode || SearchPattern.Length == 0 || _document is not { } document)
        {
            return;
        }

        Remember(replacement: true);
        if (IsWide)
        {
            await _services!.ReplaceAllInScopeAsync().ConfigureAwait(true); // Find and Replace's, which asks first
            return;
        }

        if (_editor.IsReadOnly)
        {
            return;
        }

        var query = new FindQuery(SearchPattern, MatchCase, WholeWords, UseRegex);
        var replace = Replacer();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var version = document.Version;
            var snapshot = document.CreateSnapshot();
            var (start, end) = Range();
            var (result, error) = await Task.Run(() => Search(snapshot, query, int.MaxValue, stop: null, start, end, replace)).ConfigureAwait(true);
            if (!ReferenceEquals(version, document.Version) || _document != document)
            {
                continue; // edited meanwhile: the matches moved
            }

            if (result is null)
            {
                _error = error;
                UpdateStatus();
                return;
            }

            if (Area.ReadOnlySectionProvider is { } readOnly && result.Matches.Any(m => !readOnly.CanInsert(m.Offset)))
            {
                return;
            }

            DocumentEdits.Apply(document, [.. result.Matches.Select((m, i) => (m.Offset, m.Length, result.Replacements![i]))]);
            return;
        }
    }

    // ------------------------------------------------------------------ keys and drawing

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var primary = e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta;
        switch (e.Key)
        {
            case Key.F when primary:
                Reactivate(); // Find again in the widget: its text selected, as in the editor
                break;
            case Key.H when primary:
                IsReplaceMode = true;
                break;
            case Key.Enter when _replace.IsKeyboardFocusWithin:
                ReplaceNext();
                break;
            case Key.Enter or Key.F3 when shift:
                Remember(replacement: false);
                FindPrevious();
                break;
            case Key.Enter or Key.F3:
                Remember(replacement: false);
                FindNext();
                break;
            case Key.Escape:
                Close();
                break;
            case Key.R when e.KeyModifiers == KeyModifiers.Alt:
                ReplaceNext();
                break;
            case Key.A when e.KeyModifiers == KeyModifiers.Alt:
                ReplaceAll();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        e.Handled = true; // not through to the text under it
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!textView.VisualLinesValid || textView.VisualLines.Count == 0 || _results.Count == 0)
        {
            return;
        }

        // Only the visible matches, as AvaloniaEdit's search drew them.
        var start = textView.VisualLines[0].FirstDocumentLine.Offset;
        var end = textView.VisualLines[^1].LastDocumentLine.EndOffset;
        var brush = _editor.SearchResultsBrush;
        foreach (var match in _results.FindOverlappingSegments(start, end - start))
        {
            var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true, CornerRadius = 0 };
            builder.AddSegment(textView, match);
            if (builder.CreateGeometry() is { } geometry)
            {
                drawingContext.DrawGeometry(brush, null, geometry);
            }
        }
    }
}
