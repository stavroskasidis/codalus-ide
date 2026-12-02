using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Threading;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Testing;

namespace Codalus.Shell.ViewModels;

/// <summary>Which outcome style (icon color class) applies; color is never the only cue (the icon shape differs too).</summary>
public sealed record OutcomeStyle(TestOutcome Outcome)
{
    public bool IsPassed => Outcome == TestOutcome.Passed;

    public bool IsFailed => Outcome.IsFailure();

    public bool IsSkipped => Outcome == TestOutcome.Skipped;

    public bool IsRunning => Outcome is TestOutcome.Running or TestOutcome.Queued;

    public bool IsNone => Outcome == TestOutcome.None;
}

/// <summary>One visible line of the Test Explorer (the arranged tree is flattened so the list can virtualize).</summary>
public sealed class TestRowViewModel(TestGroup group, int depth, bool expanded) : ObservableObject, ITreeRow
{
    private TestGroup _group = group;
    private bool _isExpanded = expanded;

    public TestGroup Group
    {
        get => _group;
        set
        {
            if (!ReferenceEquals(_group, value))
            {
                _group = value;
                OnPropertyChanged(nameof(Label));
                OnPropertyChanged(nameof(Detail));
                OnPropertyChanged(nameof(HasDetail));
                OnPropertyChanged(nameof(OutcomeIcon));
                OnPropertyChanged(nameof(Style));
                OnPropertyChanged(nameof(HasChildren));
                OnPropertyChanged(nameof(Chevron));
                OnPropertyChanged(nameof(Error));
                OnPropertyChanged(nameof(HasError));
                OnPropertyChanged(nameof(AccessibleName));
                OnPropertyChanged(nameof(Tooltip));
            }
        }
    }

    public string Key => _group.Key;

    public int Depth { get; } = depth;

    public Thickness Indent => new(4 + (Depth * TreeMetrics.IndentPerLevel), 0, 0, 0);

    public string Label => _group.Label;

    /// <summary>The duration of a test, or the number of tests in a group.</summary>
    public string? Detail => _group.Node is { IsLeaf: true, Result.Duration: { } duration }
        ? TestExplorerViewModel.Format(duration)
        : _group.Children.Count > 0 ? _group.Tests.ToString(CultureInfo.CurrentCulture) : _group.Node?.Description;

    public bool HasDetail => Detail is not null;

    public string? Error => _group.Node?.Error;

    public bool HasError => Error is not null;

    public string OutcomeIcon => Icons(_group.Outcome);

    public OutcomeStyle Style => new(_group.Outcome);

    public bool HasChildren => _group.Children.Count > 0;

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetField(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(Chevron));
            }
        }
    }

    public string? Chevron => HasChildren ? (_isExpanded ? "chevron-down" : "chevron-right") : null;

    public string? Tooltip => _group.Node?.FullLabel;

    /// <summary>
    /// The row's name for a screen reader: a group's expansion, level and place are its tree item's
    /// (<see cref="Views.TreeRowsList"/>, M57), not words in its name.
    /// </summary>
    public string AccessibleName => HasDetail
        ? Localizer.Format("msg.testExplorer.rowNameDetail", "{0}, {1}, {2}", Label, TestExplorerViewModel.OutcomeLabel(_group.Outcome), Detail)
        : Localizer.Format("msg.testExplorer.rowName", "{0}, {1}", Label, TestExplorerViewModel.OutcomeLabel(_group.Outcome));

    internal static string Icons(TestOutcome outcome) => outcome switch
    {
        TestOutcome.Passed => "test-passed",
        TestOutcome.Failed or TestOutcome.Errored => "test-failed",
        TestOutcome.Skipped => "test-skipped",
        TestOutcome.Running or TestOutcome.Queued => "test-running",
        _ => "test-none",
    };
}

/// <summary>A frame of the selected test's stack trace; frames with a location open it.</summary>
public sealed record StackFrameRow(string Text, string? File, int Line)
{
    public bool HasLocation => File is not null;
}

/// <summary>An earlier result of the selected test.</summary>
public sealed record HistoryRow(string Outcome, string When, string Duration, string Icon, OutcomeStyle Style);

/// <summary>
/// The Test Explorer (ADR 0010): the tests of every controller, arranged (<see cref="TestProjection"/>), filtered and
/// flattened for a virtualized list; the selected test's details; the toolbar. Rebuilds are coalesced and keep
/// expansion and selection by key. Changes to the tests show at most every <see cref="ChangeInterval"/>, and not while
/// the explorer is hidden: it catches up once when it's shown (M56).
/// </summary>
public sealed class TestExplorerViewModel : ObservableObject
{
    public const string ToolWindowId = "testExplorer";

    /// <summary>
    /// The least time between two rebuilds for changes to the tests (discovery, a run's results): each rebuild arranges
    /// every test, and the service reports changes every 50 ms. The last change always shows.
    /// </summary>
    public static readonly TimeSpan ChangeInterval = TimeSpan.FromMilliseconds(200);

    private static readonly TimeSpan s_filterDelay = TimeSpan.FromMilliseconds(150);
    private readonly ShellHost _shell;
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _filterTimer;
    private readonly DispatcherTimer _changeTimer = new();
    private long _lastRefresh;
    private readonly ShownViews _views = new();
    private bool _changedWhileHidden;
    private ObservableCollection<TestRowViewModel> _rows = [];
    private TestRowViewModel? _selected;
    private string _filterText = string.Empty;
    private TestFilter _filter = TestFilter.Empty;
    private TestGrouping _grouping = TestGrouping.Hierarchy;
    private string _summary = string.Empty;
    private int _refreshQueued;
    private Playlist? _playlist;
    private IReadOnlyList<Playlist> _playlists = [];

    public TestExplorerViewModel(ShellHost shell)
    {
        _shell = shell;
        _filterTimer = new DispatcherTimer { Interval = s_filterDelay };
        _filterTimer.Tick += (_, _) =>
        {
            _filterTimer.Stop();
            _filter = TestFilter.Parse(_filterText);
            Refresh();
        };
        _changeTimer.Tick += (_, _) =>
        {
            _changeTimer.Stop();
            OnTestsChanged();
        };
        shell.Tests.Changed += (_, _) => QueueRefresh();
        shell.Tests.RunningChanged += (_, _) => Ui.Post(() =>
        {
            OnPropertyChanged(nameof(IsRunning));
            OnPropertyChanged(nameof(IsIdle));
        });
        RunAllCommand = new RelayCommand(() => _ = shell.RunTestsAsync(TestRunKind.Run, null));
        RunFailedCommand = new RelayCommand(() => _ = shell.Tests.RunFailedAsync());
        RunNotRunCommand = new RelayCommand(() => _ = shell.Tests.RunNotRunAsync());
        RunSelectedCommand = new RelayCommand(() => _ = RunSelectedAsync(TestRunKind.Run));
        DebugSelectedCommand = new RelayCommand(() => _ = RunSelectedAsync(TestRunKind.Debug));
        CoverSelectedCommand = new RelayCommand(() => _ = RunSelectedAsync(TestRunKind.Coverage));
        RepeatLastCommand = new RelayCommand(() => _ = shell.Tests.RepeatLastAsync());
        CancelCommand = new RelayCommand(shell.Tests.Cancel);
        RefreshCommand = new RelayCommand(() => _ = shell.RefreshTestsAsync());
        CollapseAllCommand = new RelayCommand(CollapseAll);
        OpenFrameCommand = new RelayCommand(p =>
        {
            if (p is StackFrameRow { File: { } file } frame)
            {
                _ = shell.OpenFileAsync(file, preview: false, new LanguageServices.Protocol.Position(Math.Max(0, frame.Line - 1), 0));
            }
        });
        ShowFullOutputCommand = new RelayCommand(ShowFullOutput);
        Refresh();
    }

    public ObservableCollection<TestRowViewModel> Rows
    {
        get => _rows;
        private set => SetField(ref _rows, value);
    }

    public IReadOnlyList<string> Groupings { get; } = [Localizer.Get("msg.testExplorer.groupProjectNamespaceClass", "Project, Namespace, Class"), Localizer.Get("msg.testExplorer.groupProject", "Project"), Localizer.Get("msg.testExplorer.groupOutcome", "Outcome"), Localizer.Get("msg.testExplorer.groupTraits", "Traits"), Localizer.Get("msg.testExplorer.groupDuration", "Duration")];

    public int GroupingIndex
    {
        get => (int)_grouping;
        set
        {
            var grouping = (TestGrouping)Math.Clamp(value, 0, Groupings.Count - 1);
            if (grouping != _grouping)
            {
                _grouping = grouping;
                OnPropertyChanged();
                Refresh();
            }
        }
    }

    public TestGrouping Grouping
    {
        get => _grouping;
        set => GroupingIndex = (int)value;
    }

    public string FilterText
    {
        get => _filterText;
        set
        {
            if (SetField(ref _filterText, value))
            {
                _filterTimer.Stop();
                _filterTimer.Start();
            }
        }
    }

    /// <summary>Applies the filter now (tests and Enter in the filter box).</summary>
    public void ApplyFilter()
    {
        _filterTimer.Stop();
        _filter = TestFilter.Parse(_filterText);
        Refresh();
    }

    private IReadOnlyList<TestEnvironment> _environments = [];
    private TestEnvironment? _environment;

    /// <summary>Where tests run (M21b): here, or an environment of <c>testenvironments.json</c>.</summary>
    public IReadOnlyList<string> EnvironmentNames => [Localizer.Get("msg.testExplorer.local", "Local"), .. _environments.Select(e => e.Name)];

    public bool HasEnvironments => _environments.Count > 0;

    public int EnvironmentIndex
    {
        get => _environment is null ? 0 : _environments.ToList().FindIndex(e => e.Name == _environment.Name) + 1;
        set
        {
            var environment = value <= 0 || value > _environments.Count ? null : _environments[value - 1];
            if (environment?.Name != _environment?.Name)
            {
                _environment = environment;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>The environment tests run in; null for this machine.</summary>
    public TestEnvironment? Environment => _environment;

    public void SetEnvironments(IReadOnlyList<TestEnvironment> environments)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => SetEnvironments(environments));
            return;
        }

        _environments = environments;
        _environment = environments.FirstOrDefault(e => e.Name == _environment?.Name);
        OnPropertyChanged(nameof(EnvironmentNames));
        OnPropertyChanged(nameof(HasEnvironments));
        OnPropertyChanged(nameof(EnvironmentIndex));
    }

    public IReadOnlyList<string> PlaylistNames => [Localizer.Get("msg.testExplorer.allTests", "All Tests"), .. _playlists.Select(p => p.Name)];

    public int PlaylistIndex
    {
        get => _playlist is null ? 0 : _playlists.ToList().FindIndex(p => p.Name == _playlist.Name) + 1;
        set
        {
            var playlist = value <= 0 || value > _playlists.Count ? null : _playlists[value - 1];
            if (playlist?.Name != _playlist?.Name)
            {
                _playlist = playlist;
                OnPropertyChanged();
                Refresh();
            }
        }
    }

    public Playlist? Playlist => _playlist;

    public void SetPlaylists(IReadOnlyList<Playlist> playlists, string? select = null)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => SetPlaylists(playlists, select));
            return;
        }

        _playlists = playlists;
        OnPropertyChanged(nameof(PlaylistNames));
        if (select is not null || (_playlist is not null && playlists.All(p => p.Name != _playlist.Name)))
        {
            _playlist = playlists.FirstOrDefault(p => p.Name == select);
            Refresh();
        }

        OnPropertyChanged(nameof(PlaylistIndex));
    }

    public string Summary
    {
        get => _summary;
        private set => SetField(ref _summary, value);
    }

    public bool HasTests => Rows.Count > 0;

    public bool IsEmpty => Rows.Count == 0;

    public string EmptyText => _shell.Tests.Controllers.Count == 0
        ? (_shell.Solutions.IsOpen ? Localizer.Get("msg.testExplorer.noTestProjects", "No test projects found in this solution.") : Localizer.Get("msg.testExplorer.openASolutionWithTestProjects", "Open a solution with test projects."))
        : _filter.IsEmpty && _playlist is null ? Localizer.Get("msg.testExplorer.noTestsFoundYet", "No tests found yet. Build the solution to discover them.") : Localizer.Get("msg.testExplorer.noTestsMatchTheFilter", "No tests match the filter.");

    public bool IsRunning => _shell.Tests.IsRunning;

    public bool IsIdle => !_shell.Tests.IsRunning;

    public RelayCommand RunAllCommand { get; }

    public RelayCommand RunFailedCommand { get; }

    public RelayCommand RunNotRunCommand { get; }

    public RelayCommand RunSelectedCommand { get; }

    public RelayCommand DebugSelectedCommand { get; }

    public RelayCommand CoverSelectedCommand { get; }

    public RelayCommand RepeatLastCommand { get; }

    public RelayCommand CancelCommand { get; }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand CollapseAllCommand { get; }

    public RelayCommand OpenFrameCommand { get; }

    /// <summary>Opens the selected test's whole result in a read-only editor tab (the details pane shows part of a long one).</summary>
    public RelayCommand ShowFullOutputCommand { get; }

    public TestRowViewModel? Selected
    {
        get => _selected;
        set
        {
            if (SetField(ref _selected, value))
            {
                UpdateDetails();
                _shell.Workbench.Context.Set("testExplorerSelection", value is not null);
            }
        }
    }

    // ------------------------------------------------------------------ details

    public bool HasDetails => DetailsTitle is not null;

    public string? DetailsTitle { get; private set; }

    public string? DetailsOutcome { get; private set; }

    public string DetailsIcon { get; private set; } = "test-none";

    public OutcomeStyle DetailsStyle { get; private set; } = new(TestOutcome.None);

    public string? DetailsMessage { get; private set; }

    public bool HasMessage => DetailsMessage is not null;

    public string? DetailsExpected { get; private set; }

    public string? DetailsActual { get; private set; }

    public bool HasExpected => DetailsExpected is not null || DetailsActual is not null;

    public IReadOnlyList<StackFrameRow> DetailsFrames { get; private set; } = [];

    public bool HasFrames => DetailsFrames.Count > 0;

    public string? DetailsOutput { get; private set; }

    public bool HasOutput => !string.IsNullOrEmpty(DetailsOutput);

    /// <summary>
    /// The most of a test's output the details pane shows, its end; and of a message, an expected or an actual value, its
    /// start (M56: a test's megabytes of output were laid out whole in the pane, at each selection and each resize).
    /// </summary>
    internal const int DetailsTextLength = 32 * 1024;

    /// <summary>Whether the pane shows only part of the result's text: Show Full Output opens all of it.</summary>
    public bool IsDetailsCut { get; private set; }

    private string? _outputSource; // the output DetailsOutput was cut from: cut once per result, not at each refresh
    private string? _outputShown;

    public IReadOnlyList<HistoryRow> DetailsHistory { get; private set; } = [];

    public bool HasHistory => DetailsHistory.Count > 1;

    public string? DetailsSource { get; private set; }

    public bool HasSource => DetailsSource is not null;

    private void UpdateDetails()
    {
        var node = _selected?.Group.Node is { } n ? _shell.Tests.Find(n.Key) : null;
        if (node is null || _selected is null)
        {
            DetailsTitle = _selected?.Label;
            DetailsOutcome = _selected is null ? null : Localizer.Format("msg.testExplorer.outcomeTests", "{0} · {1} tests", OutcomeLabel(_selected.Group.Outcome), _selected.Group.Tests);
            DetailsMessage = DetailsExpected = DetailsActual = DetailsOutput = DetailsSource = null;
            DetailsFrames = [];
            DetailsHistory = [];
            IsDetailsCut = false;
        }
        else
        {
            var result = node.IsLeaf ? node.Result : null;
            DetailsTitle = node.FullLabel;
            var outcome = node.IsLeaf ? node.Outcome : node.AggregateOutcome();
            var outcomeText = result?.Duration is { } d ? Localizer.Format("msg.testExplorer.outcomeIn", "{0} in {1}", OutcomeLabel(outcome), Format(d)) : OutcomeLabel(outcome);
            DetailsOutcome = result is null ? outcomeText : $"{outcomeText} · {result.Finished.LocalDateTime.ToString("g", CultureInfo.CurrentCulture)}";
            DetailsIcon = TestRowViewModel.Icons(outcome);
            DetailsStyle = new OutcomeStyle(outcome);
            var message = result is { Messages.Count: > 0 } ? result.Messages[0] : null;
            var fullMessage = message?.Message is { Length: > 0 } text ? text : node.Error;
            DetailsMessage = Head(fullMessage);
            DetailsExpected = Head(message?.Expected);
            DetailsActual = Head(message?.Actual);
            DetailsFrames = [.. StackTraces.Parse(message?.StackTrace).Select(f => new StackFrameRow(f.Text.Trim(), f.File, f.Line))];
            if (!ReferenceEquals(result?.Output, _outputSource))
            {
                _outputSource = result?.Output;
                _outputShown = Tail(_outputSource);
            }

            DetailsOutput = _outputShown;
            IsDetailsCut = Longer(fullMessage) || Longer(message?.Expected) || Longer(message?.Actual) || Longer(result?.Output);
            DetailsSource = node.Uri is { } uri && LanguageServices.Protocol.DocumentUris.ToPath(uri) is { } path
                ? $"{Path.GetFileName(path)}:{(node.Range?.StartLine ?? 0) + 1}"
                : null;
            DetailsHistory = [.. _shell.Tests.History(node.Key).Select(h => new HistoryRow(
                OutcomeLabel(h.Outcome),
                h.Finished.LocalDateTime.ToString("g", CultureInfo.CurrentCulture),
                h.Duration is { } hd ? Format(hd) : string.Empty,
                TestRowViewModel.Icons(h.Outcome),
                new OutcomeStyle(h.Outcome)))];
        }

        foreach (var name in new[]
        {
            nameof(HasDetails), nameof(DetailsTitle), nameof(DetailsOutcome), nameof(DetailsIcon), nameof(DetailsStyle), nameof(DetailsMessage), nameof(HasMessage),
            nameof(DetailsExpected), nameof(DetailsActual), nameof(HasExpected), nameof(DetailsFrames), nameof(HasFrames), nameof(DetailsOutput), nameof(HasOutput),
            nameof(DetailsHistory), nameof(HasHistory), nameof(DetailsSource), nameof(HasSource), nameof(IsDetailsCut),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private static bool Longer(string? text) => text?.Length > DetailsTextLength;

    /// <summary>The start of a long text, to a line's end where one is near: the rest is in Show Full Output.</summary>
    private static string? Head(string? text)
    {
        if (!Longer(text))
        {
            return text;
        }

        var end = text!.LastIndexOf('\n', DetailsTextLength - 1, 4096) is var newline and >= 0 ? newline : DetailsTextLength;
        if (char.IsHighSurrogate(text[end - 1]))
        {
            end--;
        }

        return text[..end] + "\n…";
    }

    /// <summary>The end of a long text, from a line's start where one is near.</summary>
    private static string? Tail(string? text)
    {
        if (!Longer(text))
        {
            return text;
        }

        var start = text!.Length - DetailsTextLength;
        start = text.IndexOf('\n', start, 4096) is var newline and >= 0 ? newline + 1 : start;
        if (char.IsLowSurrogate(text[start]))
        {
            start++;
        }

        return "…\n" + text[start..];
    }

    private void ShowFullOutput()
    {
        if (_selected?.Group.Node is { } selected && _shell.Tests.Find(selected.Key) is { } node)
        {
            _shell.OpenTestDetails(node.FullLabel, DetailsText(node, node.IsLeaf ? node.Result : null));
        }
    }

    /// <summary>
    /// What the details pane shows of a test, as text: the test, its outcome, its messages (expected and actual values,
    /// stack traces) and its output; where the pane shows the node's error (a discovery or build error, a group's), that.
    /// </summary>
    internal static string DetailsText(TestNode node, TestResult? result)
    {
        var text = new System.Text.StringBuilder();
        text.AppendLine(node.FullLabel);
        if (result is not null)
        {
            text.AppendLine(result.Duration is { } d ? Localizer.Format("msg.testExplorer.outcomeIn", "{0} in {1}", OutcomeLabel(result.Outcome), Format(d)) : OutcomeLabel(result.Outcome));
        }

        if (result is not { Messages: [{ Message.Length: > 0 }, ..] } && node.Error is { Length: > 0 } error)
        {
            text.AppendLine(error);
        }

        if (result is null)
        {
            return text.ToString();
        }

        foreach (var message in result.Messages)
        {
            text.AppendLine(message.Message);
            if (message.Expected is { } expected)
            {
                text.Append(Localizer.Get("testExplorer.expected", "Expected  ").Trim()).Append(": ").AppendLine(expected);
            }

            if (message.Actual is { } actual)
            {
                text.Append(Localizer.Get("testExplorer.actual", "Actual  ").Trim()).Append(": ").AppendLine(actual);
            }

            if (message.StackTrace is { } stack)
            {
                text.AppendLine(stack);
            }
        }

        if (result.Output.Length > 0)
        {
            text.AppendLine().AppendLine(result.Output);
        }

        return text.ToString();
    }

    /// <summary>Opens the selected test's source (double-click, Enter).</summary>
    public Task OpenSelectedAsync()
    {
        if (_selected?.Group.Node is { Uri: { } uri } node && LanguageServices.Protocol.DocumentUris.ToPath(uri) is { } path)
        {
            return _shell.OpenFileAsync(path, preview: true, new LanguageServices.Protocol.Position(node.Range?.StartLine ?? 0, 0));
        }

        return Task.CompletedTask;
    }

    // ------------------------------------------------------------------ running

    /// <summary>The keys of the selected row's tests (the row itself, or a synthetic group's tests).</summary>
    public IReadOnlyList<string> SelectedKeys => _selected is null ? [] : [.. _selected.Group.RunKeys()];

    private Task RunSelectedAsync(TestRunKind kind) =>
        _selected is null ? _shell.RunTestsAsync(kind, null) : _shell.RunTestsAsync(kind, SelectedKeys);

    // ------------------------------------------------------------------ rows

    /// <summary>
    /// Refreshes once on the UI thread for any number of changes. The test service raises Changed on its own threads,
    /// so the flag is atomic and the refresh is always posted (a refresh off the UI thread crashed a run on Linux, M34d).
    /// </summary>
    private void QueueRefresh()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) == 1)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            Interlocked.Exchange(ref _refreshQueued, 0);
            OnTestsChanged();
        });
    }

    /// <summary>
    /// The tests changed: a rebuild now, or when <see cref="ChangeInterval"/> has passed since the last one, or, while the
    /// explorer is hidden, none until it's shown. Each rebuild used to come at every change, shown or not: 50-100 ms of
    /// the UI thread twenty times a second for 100K tests during discovery and runs (M56).
    /// </summary>
    private void OnTestsChanged()
    {
        if (!_views.Any)
        {
            _changedWhileHidden = true;
            return;
        }

        var wait = ChangeInterval - System.Diagnostics.Stopwatch.GetElapsedTime(_lastRefresh);
        if (wait > TimeSpan.Zero)
        {
            if (!_changeTimer.IsEnabled)
            {
                _changeTimer.Interval = wait;
                _changeTimer.Start();
            }

            return;
        }

        Refresh();
    }

    /// <summary>Whether a view said the explorer is shown (tests).</summary>
    internal bool IsViewShown => _views.Any;

    /// <summary>The rebuilds of the arranged tree (tests).</summary>
    internal int Builds { get; private set; }

    /// <summary>
    /// A view tells whether it shows the explorer (attached and visible): changes to the tests rebuild nothing while none
    /// does, and one rebuild catches up when one does again.
    /// </summary>
    public void SetViewShown(object view, bool shown)
    {
        if (_views.Set(view, shown) && shown && _changedWhileHidden)
        {
            _changedWhileHidden = false;
            QueueRefresh();
        }
    }

    public void Refresh()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            QueueRefresh();
            return;
        }

        Builds++;
        _lastRefresh = System.Diagnostics.Stopwatch.GetTimestamp();
        _changeTimer.Stop(); // this rebuild shows the changes it waited for
        _changedWhileHidden = false;
        var playlist = _playlist is null ? null : new HashSet<string>(_playlist.Tests, StringComparer.Ordinal);
        var (groups, summary) = _shell.Tests.Read(roots => (TestProjection.Build(roots, _grouping, _filter, playlist), TestProjection.Summary(roots)));
        Summary = summary;
        var rows = new List<(TestGroup Group, int Depth)>();
        foreach (var group in groups)
        {
            Flatten(group, 0, rows);
        }

        Apply(rows);
        OnPropertyChanged(nameof(HasTests));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
        UpdateDetails();
    }

    /// <summary>Groups start expanded down to classes (hierarchy) or one level (other groupings); the user's choice sticks.</summary>
    private bool IsExpanded(TestGroup group, int depth) =>
        group.Children.Count > 0 && !_collapsed.Contains(group.Key) && (_expanded.Contains(group.Key) || (_grouping == TestGrouping.Hierarchy ? depth < 2 : depth < 1) || !_filter.IsEmpty);

    private void Flatten(TestGroup group, int depth, List<(TestGroup, int)> rows)
    {
        rows.Add((group, depth));
        if (IsExpanded(group, depth))
        {
            foreach (var child in group.Children)
            {
                Flatten(child, depth + 1, rows);
            }
        }
    }

    /// <summary>Updates <see cref="Rows"/> in place for small changes (scroll position is kept); large ones swap the list.</summary>
    private void Apply(List<(TestGroup Group, int Depth)> rows)
    {
        var selectedKey = _selected?.Key;
        var prefix = 0;
        while (prefix < rows.Count && prefix < Rows.Count && Rows[prefix].Key == rows[prefix].Group.Key && Rows[prefix].Depth == rows[prefix].Depth)
        {
            Rows[prefix].Group = rows[prefix].Group;
            Rows[prefix].IsExpanded = IsExpanded(rows[prefix].Group, rows[prefix].Depth);
            prefix++;
        }

        var suffix = 0;
        while (suffix < rows.Count - prefix && suffix < Rows.Count - prefix
               && Rows[Rows.Count - 1 - suffix].Key == rows[rows.Count - 1 - suffix].Group.Key
               && Rows[Rows.Count - 1 - suffix].Depth == rows[rows.Count - 1 - suffix].Depth)
        {
            var (group, depth) = rows[rows.Count - 1 - suffix];
            Rows[Rows.Count - 1 - suffix].Group = group;
            Rows[Rows.Count - 1 - suffix].IsExpanded = IsExpanded(group, depth);
            suffix++;
        }

        var removed = Rows.Count - suffix - prefix;
        var added = rows.Count - suffix - prefix;
        if (removed + added > 200)
        {
            // One reset instead of thousands of change events (filtering a large tree).
            Rows = new ObservableCollection<TestRowViewModel>(rows.Select((r, i) =>
                i < prefix ? Rows[i] : i >= rows.Count - suffix ? Rows[Rows.Count - (rows.Count - i)] : new TestRowViewModel(r.Group, r.Depth, IsExpanded(r.Group, r.Depth))));
        }
        else
        {
            for (var i = Rows.Count - suffix - 1; i >= prefix; i--)
            {
                Rows.RemoveAt(i);
            }

            for (var i = prefix; i < rows.Count - suffix; i++)
            {
                Rows.Insert(i, new TestRowViewModel(rows[i].Group, rows[i].Depth, IsExpanded(rows[i].Group, rows[i].Depth)));
            }
        }

        var selected = selectedKey is null ? null : Rows.FirstOrDefault(r => r.Key == selectedKey);
        if (!ReferenceEquals(selected, _selected))
        {
            _selected = selected;
            OnPropertyChanged(nameof(Selected));
        }
    }

    public void SetExpanded(TestRowViewModel row, bool expanded)
    {
        if (!row.HasChildren || row.IsExpanded == expanded)
        {
            return;
        }

        if (expanded)
        {
            _expanded.Add(row.Key);
            _collapsed.Remove(row.Key);
        }
        else
        {
            _collapsed.Add(row.Key);
            _expanded.Remove(row.Key);
        }

        Refresh();
    }

    private void CollapseAll()
    {
        _expanded.Clear();
        foreach (var row in Rows.Where(r => r.HasChildren))
        {
            _collapsed.Add(row.Key);
        }

        Refresh();
    }

    /// <summary>Selects (and reveals) the row of a test item.</summary>
    public void Reveal(string key)
    {
        if (_shell.Tests.Find(key) is not { } node)
        {
            return;
        }

        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            _expanded.Add(parent.Key);
            _collapsed.Remove(parent.Key);
        }

        Refresh();
        Selected = Rows.FirstOrDefault(r => r.Group.Node?.Key == key) ?? Selected;
    }

    internal static string Format(TimeSpan duration) =>
        duration.TotalSeconds >= 1
            ? duration.TotalSeconds.ToString("0.00", CultureInfo.CurrentCulture) + " s"
            : duration.TotalMilliseconds < 1 ? "< 1 ms" : duration.TotalMilliseconds.ToString("0", CultureInfo.CurrentCulture) + " ms";

    /// <summary>An outcome as the window shows it (translated).</summary>
    internal static string OutcomeLabel(TestOutcome outcome) => outcome switch
    {
        TestOutcome.Passed => Localizer.Get("msg.testExplorer.passed", "Passed"),
        TestOutcome.Failed => Localizer.Get("msg.testExplorer.failed", "Failed"),
        TestOutcome.Errored => Localizer.Get("msg.testExplorer.error", "Error"),
        TestOutcome.Skipped => Localizer.Get("msg.testExplorer.skipped", "Skipped"),
        TestOutcome.Running => Localizer.Get("msg.testExplorer.running", "Running"),
        TestOutcome.Queued => Localizer.Get("msg.testExplorer.queued", "Queued"),
        _ => Localizer.Get("msg.testExplorer.notRun", "Not run"),
    };

    /// <summary>An outcome in English, for the text Ask AI sends to the model.</summary>
    internal static string OutcomeText(TestOutcome outcome) => outcome switch
    {
        TestOutcome.Passed => "Passed",
        TestOutcome.Failed => "Failed",
        TestOutcome.Errored => "Error",
        TestOutcome.Skipped => "Skipped",
        TestOutcome.Running => "Running",
        TestOutcome.Queued => "Queued",
        _ => "Not run",
    };
}
