using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Git;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Editor;

/// <summary>
/// The change peek (ADR 0008), as in the classic IDE: a click on a change marker, or Peek Change, opens the file's
/// working-tree diff between the editor's lines, under the change, and the lines below move down to make room. The editor
/// keeps the room on a row of its own under the line (<see cref="EditorInsights.KeepRoomBelow"/>); the peek is drawn over
/// it from a layer above the editor and follows it as the editor scrolls. Its toolbar's Stage Lines and Undo Lines act on
/// the change at its caret or the selected lines, then it closes; Escape, × or another click on the marker closes it too.
/// </summary>
public sealed class ChangePeek
{
    private readonly TextEditor _editor;
    private readonly CodeEditorController _controller;
    private readonly IEditorServices _services;
    private readonly EditorFont _font;
    private readonly Canvas _layer = new() { ClipToBounds = true, Background = null };
    private Border? _frame;
    private DiffView? _view;
    private int _openingLine;
    private bool _focusWhenShown;

    public ChangePeek(TextEditor editor, CodeEditorController controller, IEditorServices services, EditorFont font)
    {
        _editor = editor;
        _controller = controller;
        _services = services;
        _font = font;
        controller.GitMargin.ChangeClicked += (_, block) => Toggle(block);
    }

    /// <summary>The layer the peek is drawn on: the editor's view stacks it over the editor.</summary>
    public Control Layer => _layer;

    /// <summary>Whether the peek is open, or opening (its diff is read first, then it is drawn).</summary>
    public bool IsOpen => _view is not null;

    /// <summary>The diff the peek shows, while it is open.</summary>
    public DiffView? View => _view;

    /// <summary>The 1-based line the peek is under (or opens under), while it is open.</summary>
    public int? Line => _view is null ? null : _frame is null ? _openingLine : _controller.Insights.RoomLine;

    /// <summary>The peek's frame (tests): where it is drawn, and whether it shows.</summary>
    internal Border? Frame => _frame;

    /// <summary>
    /// Peek Change at the caret: opens the peek under the change on the caret's line (or right above or below removed
    /// lines), or closes it when it is open there. False when the line has no change.
    /// </summary>
    public bool ToggleAtCaret()
    {
        if (_controller.GitMargin.BlockAt(_editor.TextArea.Caret.Line) is not { } block)
        {
            return false;
        }

        Toggle(block);
        return true;
    }

    /// <summary>A marker's click: opens the peek under its change, or closes it when it is already open there.</summary>
    public void Toggle(ChangeBlock block)
    {
        if (IsOpen && Line == block.PeekLine)
        {
            Close();
            return;
        }

        Open(block);
    }

    /// <summary>Opens the peek under a block of changed lines, at its change.</summary>
    public void Open(ChangeBlock block)
    {
        Close(focusEditor: false);
        var path = _controller.Model.Path;
        if (_services.NewChangePeekDiff(path) is not { } viewModel)
        {
            _services.ShowMessage(Localizer.Get("msg.changePeek.notInRepository", "This file is not in a git repository."));
            return;
        }

        viewModel.StartLine = block.First;
        var view = new DiffView(viewModel, _font, peek: true);
        view.Applied += OnApplied;
        _view = view;
        _openingLine = block.PeekLine;
        _ = ShowAsync(view, block, Path.GetFileName(path));
    }

    /// <summary>
    /// Reads the diff, then draws the peek over room kept under the block's line, at its change: read first, as a diff
    /// document is before it is shown, so the view's first layout has the lines and puts the caret on the change.
    /// </summary>
    private async Task ShowAsync(DiffView view, ChangeBlock block, string name)
    {
        try
        {
            await view.ViewModel.LoadAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is GitException or InvalidOperationException or IOException)
        {
            if (ReferenceEquals(view, _view))
            {
                Close(focusEditor: false);
            }

            _services.ShowMessage(ex.Message);
            return;
        }

        if (!ReferenceEquals(view, _view))
        {
            return; // closed, or opened elsewhere, while it read
        }

        _frame = FrameFor(view, name);
        _layer.Children.Add(_frame);
        _controller.Insights.KeepRoomBelow(block.PeekLine, RoomHeight());
        var text = _editor.TextArea.TextView;
        text.ScrollOffsetChanged += OnMoved;
        text.VisualLinesChanged += OnMoved;
        text.SizeChanged += OnMoved;
        _editor.Document.Changed += OnTextChanged;
        _focusWhenShown = true;
        Position();
    }

    /// <summary>Closes the peek: the lines below close up, and the editor gets the focus back if the peek had it.</summary>
    public void Close() => Close(focusEditor: true);

    private void Close(bool focusEditor)
    {
        if (_view is not { } view)
        {
            return;
        }

        var frame = _frame;
        var hadFocus = frame?.IsKeyboardFocusWithin == true;
        _frame = null;
        _view = null;
        view.Applied -= OnApplied;
        if (frame is not null)
        {
            var text = _editor.TextArea.TextView;
            text.ScrollOffsetChanged -= OnMoved;
            text.VisualLinesChanged -= OnMoved;
            text.SizeChanged -= OnMoved;
            _editor.Document.Changed -= OnTextChanged;
            _layer.Children.Remove(frame);
            _controller.Insights.ReleaseRoom();
        }

        view.ViewModel.Close();
        if (focusEditor && hadFocus)
        {
            _editor.TextArea.Focus();
        }
    }

    /// <summary>The editor closed: the peek goes with it.</summary>
    public void Release() => Close(focusEditor: false);

    /// <summary>Stage Lines or Undo Lines went through: the peek closes, the markers follow by themselves.</summary>
    private void OnApplied(object? sender, DiffAction action) => Close();

    /// <summary>An edit in the editor while the peek is open: the diff reads the buffer again after a pause.</summary>
    private void OnTextChanged(object? sender, EventArgs e) => _view?.ViewModel.RequestReload(TimeSpan.FromMilliseconds(300));

    private void OnMoved(object? sender, EventArgs e) => Position();

    /// <summary>
    /// The room's height: about 60% of the editor, at least 280 px (the toolbar, the sides' headers and status bars, and a
    /// few lines), leaving two of the editor's lines in view.
    /// </summary>
    private double RoomHeight()
    {
        var view = _editor.TextArea.TextView;
        var available = view.Bounds.Height > 0 ? view.Bounds.Height : 600;
        return Math.Clamp(Math.Max(available * 0.6, 280), 120, Math.Max(120, available - (2 * view.DefaultLineHeight)));
    }

    /// <summary>The frame over the room: from the editor's left edge to the text's right edge, and hidden while its line isn't laid out.</summary>
    private void Position()
    {
        var view = _editor.TextArea.TextView;
        if (_frame is not { } frame || !view.VisualLinesValid)
        {
            return; // laid out again soon: VisualLinesChanged comes back here
        }

        if (_controller.Insights.RoomBounds() is not var (top, height)
            || view.TranslatePoint(new Point(view.Bounds.Width, top - view.VerticalOffset), _layer) is not { } at
            || view.TranslatePoint(default, _layer) is not { } origin)
        {
            frame.IsVisible = false;
            return;
        }

        frame.IsVisible = true;
        frame.Width = Math.Max(0, at.X);
        frame.Height = height;
        Canvas.SetLeft(frame, 0);
        Canvas.SetTop(frame, at.Y);
        _layer.Clip = new RectangleGeometry(new Rect(0, origin.Y, Math.Max(0, at.X), view.Bounds.Height));
        if (_focusWhenShown && _view is { } diff)
        {
            // The keyboard goes to the peek once it is laid out where it shows (a control that isn't can't take it).
            _focusWhenShown = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (ReferenceEquals(diff, _view))
                {
                    diff.FocusPrimary();
                }
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>The peek's frame: a header with its title, Open and ×, the diff under it, between accent lines.</summary>
    private Border FrameFor(DiffView view, string name)
    {
        var title = new TextBlock
        {
            Text = Localizer.Format("changePeek.title", "Diff - {0}", name),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var open = new Button { Content = Localizer.Get("changePeek.open", "Open"), Classes = { "toolbar" }, Margin = new Thickness(4, 2) };
        ToolTip.SetTip(open, Localizer.Get("changePeek.openTip", "Open the diff as a document"));
        open.Click += (_, _) =>
        {
            var path = _controller.Model.Path;
            Close(focusEditor: false);
            _ = _services.OpenWorkingTreeDiffAsync(path);
        };
        var close = new Button { Classes = { "toolbar" }, Content = new Icon { Kind = "close", Width = 12, Height = 12 }, Margin = new Thickness(0, 2, 4, 2) };
        var closeName = Localizer.Get("changePeek.close", "Close peek");
        AutomationProperties.SetName(close, closeName);
        ToolTip.SetTip(close, closeName);
        close.Click += (_, _) => Close();
        var header = new DockPanel { Children = { close, open, title } };
        DockPanel.SetDock(close, Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(open, Avalonia.Controls.Dock.Right);
        var headerBorder = new Border { Child = header, BorderThickness = new Thickness(0, 0, 0, 1) };
        headerBorder.Bind(Border.BackgroundProperty, _editor.GetResourceObservable("Shell.Panel"));
        headerBorder.Bind(Border.BorderBrushProperty, _editor.GetResourceObservable("Shell.Border"));
        var body = new DockPanel { Children = { headerBorder, view } };
        DockPanel.SetDock(headerBorder, Avalonia.Controls.Dock.Top);
        var frame = new Border { Child = body, BorderThickness = new Thickness(0, 2, 0, 2) };
        frame.Bind(Border.BorderBrushProperty, _editor.GetResourceObservable("Shell.Accent"));
        frame.Bind(Border.BackgroundProperty, _editor.GetResourceObservable("Shell.Editor.Background"));
        AutomationProperties.SetName(frame, Localizer.Format("changePeek.name", "Changes in {0}", name));
        // On the way in: the diff's text areas take Escape themselves (their menus and popups are windows of their own).
        frame.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
            {
                Close();
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        return frame;
    }
}
