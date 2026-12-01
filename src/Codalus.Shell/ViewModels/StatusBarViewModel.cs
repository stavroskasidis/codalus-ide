using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows.Input;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.StatusBar;

namespace Codalus.Shell.ViewModels;

/// <summary>
/// A status bar entry. Text may start with <c>$(icon)</c> to show a built-in icon. Updated in place when only its
/// content changes (the caret position changes on every keystroke), so the button isn't recreated.
/// </summary>
public sealed partial class StatusItemViewModel : ObservableObject
{
    public StatusItemViewModel(StatusBarItem item, ICommand? command)
    {
        Item = item;
        Command = command;
        (Icon, Text) = Split(item.Text);
    }

    public StatusBarItem Item { get; private set; }

    public string? Icon { get; private set; }

    public bool HasIcon => Icon is not null;

    public string Text { get; private set; }

    public bool HasText => Text.Length > 0;

    public string? Tooltip => Item.Tooltip;

    public string AccessibleName => Item.AccessibleName ?? (Text.Length > 0 ? Text : Item.Tooltip ?? Item.Id);

    public ICommand? Command { get; private set; }

    public bool IsInteractive => Command is not null;

    /// <summary>Shows <paramref name="item"/> (same id) without recreating the view.</summary>
    public void Update(StatusBarItem item, ICommand? command)
    {
        var previous = Item;
        Item = item;
        (Icon, Text) = Split(item.Text);
        if (previous.Command != item.Command)
        {
            Command = command;
            OnPropertyChanged(nameof(Command));
            OnPropertyChanged(nameof(IsInteractive));
        }

        OnPropertyChanged(nameof(Item));
        OnPropertyChanged(nameof(Icon));
        OnPropertyChanged(nameof(HasIcon));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(HasText));
        OnPropertyChanged(nameof(Tooltip));
        OnPropertyChanged(nameof(AccessibleName));
    }

    private static (string? Icon, string Text) Split(string text)
    {
        var match = IconPrefix().Match(text);
        return match.Success ? (match.Groups[1].Value, text[match.Length..]) : (null, text);
    }

    [GeneratedRegex(@"^\$\(([a-z0-9-]+)\)\s*")]
    private static partial Regex IconPrefix();
}

public sealed class StatusBarViewModel : ObservableObject, IDisposable
{
    private readonly StatusBarService _service;
    private readonly Func<string, ICommand> _commandFor;
    private string? _message;
    private bool _isVisible = true;
    private bool _hasSolution;
    private bool _isDebugging;
    private int _messageVersion;
    private IDisposable? _messageTimeout;

    public StatusBarViewModel(StatusBarService service, Func<string, ICommand> commandFor)
    {
        _service = service;
        _commandFor = commandFor;
        service.Changed += (_, _) => Ui.Post(Refresh);
        Refresh();
    }

    public ObservableCollection<StatusItemViewModel> Left { get; } = [];

    public ObservableCollection<StatusItemViewModel> Right { get; } = [];

    /// <summary>Plugins' controls on the status bar's left (plugin API 1.5.0, <c>statusBar/left</c>), set by the shell.</summary>
    public ObservableCollection<Avalonia.Controls.Control> PluginLeft { get; } = [];

    /// <summary>Plugins' controls on its right (<c>statusBar/right</c>).</summary>
    public ObservableCollection<Avalonia.Controls.Control> PluginRight { get; } = [];

    /// <summary>A transient message, e.g. a pending key chord.</summary>
    public string? Message
    {
        get => _message;
        private set
        {
            if (SetField(ref _message, value))
            {
                OnPropertyChanged(nameof(HasMessage));
                OnPropertyChanged(nameof(DisplayMessage));
            }
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(_message);

    /// <summary>
    /// What the bar says: a running task's text ("Loading project 29 of 96: …"), else the message, else "Ready" (as
    /// the status bar of a classic IDE shows).
    /// </summary>
    public string DisplayMessage => _progressText ?? (string.IsNullOrEmpty(_message) ? "Ready" : _message);

    private string? _progressText;
    private double _progressValue;
    private bool _progressIndeterminate;
    private bool _canCancelProgress;
    private string? _progressTooltip;

    /// <summary>A task is running: the bar shows its text, a progress bar and, when it can be cancelled, a cancel button.</summary>
    public bool HasProgress => _progressText is not null;

    /// <summary>0 to 100.</summary>
    public double ProgressValue => _progressValue;

    public bool IsProgressIndeterminate => _progressIndeterminate;

    public bool CanCancelProgress => _canCancelProgress;

    public string? ProgressTooltip => _progressTooltip;

    /// <summary>Cancels the task shown (set by the shell).</summary>
    public System.Windows.Input.ICommand? CancelProgressCommand { get; set; }

    /// <summary>Lists the running tasks (set by the shell).</summary>
    public System.Windows.Input.ICommand? ShowTasksCommand { get; set; }

    /// <summary>Shows a running task; null text clears it.</summary>
    public void SetProgress(string? text, double? percent, bool canCancel, string? tooltip)
    {
        _progressText = text;
        _progressValue = percent ?? 0;
        _progressIndeterminate = text is not null && percent is null;
        _canCancelProgress = text is not null && canCancel;
        _progressTooltip = tooltip;
        OnPropertyChanged(nameof(HasProgress));
        OnPropertyChanged(nameof(DisplayMessage));
        OnPropertyChanged(nameof(ProgressValue));
        OnPropertyChanged(nameof(IsProgressIndeterminate));
        OnPropertyChanged(nameof(CanCancelProgress));
        OnPropertyChanged(nameof(ProgressTooltip));
    }

    /// <summary>A solution is open: the bar is the accent color; without one it is purple (M29).</summary>
    public bool HasSolution
    {
        get => _hasSolution;
        set
        {
            if (SetField(ref _hasSolution, value))
            {
                OnPropertyChanged(nameof(IsEmptyState));
            }
        }
    }

    /// <summary>A debug session is active: the bar is orange.</summary>
    public bool IsDebugging
    {
        get => _isDebugging;
        set
        {
            if (SetField(ref _isDebugging, value))
            {
                OnPropertyChanged(nameof(IsEmptyState));
            }
        }
    }

    /// <summary>No solution and no debug session.</summary>
    public bool IsEmptyState => !_hasSolution && !_isDebugging;

    public bool IsVisible
    {
        get => _isVisible;
        set => SetField(ref _isVisible, value);
    }

    /// <summary>Shows <paramref name="message"/>; with a timeout it disappears unless replaced meanwhile.</summary>
    public void ShowMessage(string message, TimeSpan? timeout = null)
    {
        var version = ++_messageVersion;
        Message = message;
        _messageTimeout?.Dispose();
        _messageTimeout = timeout is { } delay
            ? Avalonia.Threading.DispatcherTimer.RunOnce(
                () =>
                {
                    if (_messageVersion == version)
                    {
                        Message = null;
                    }
                },
                delay)
            : null;
    }

    public void ClearMessage()
    {
        _messageVersion++;
        Message = null;
    }

    /// <summary>Stops the message's timeout: a pending one-shot timer holds the status bar (and its shell) until it ticks.</summary>
    public void Dispose()
    {
        _messageTimeout?.Dispose();
        _messageTimeout = null;
    }

    private void Refresh()
    {
        Replace(Left, _service.GetItems(StatusBarAlignment.Left));
        Replace(Right, _service.GetItems(StatusBarAlignment.Right));
    }

    private void Replace(ObservableCollection<StatusItemViewModel> target, IReadOnlyList<StatusBarItem> items)
    {
        if (target.Select(t => t.Item).SequenceEqual(items))
        {
            return;
        }

        // Same items in the same order: update the changed ones in place.
        if (target.Select(t => t.Item.Id).SequenceEqual(items.Select(i => i.Id)))
        {
            for (var i = 0; i < items.Count; i++)
            {
                if (target[i].Item != items[i])
                {
                    target[i].Update(items[i], items[i].Command is { } command ? _commandFor(command) : null);
                }
            }

            return;
        }

        target.Clear();
        foreach (var item in items)
        {
            target.Add(new StatusItemViewModel(item, item.Command is { } command ? _commandFor(command) : null));
        }
    }
}
