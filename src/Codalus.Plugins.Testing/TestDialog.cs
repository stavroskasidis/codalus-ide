using Codalus.Plugins;

namespace Codalus.Plugins.Testing;

/// <summary>
/// A dialog the plugin shows in a test (plugin API 1.6.0): the test acts in it as the user would, through
/// <see cref="TestWindow.DialogResponder"/>, and then presses a button or cancels it. Its <see cref="Content"/> follows
/// the plugin's <see cref="IWindow.SetView"/> with the dialog's id, and <see cref="Values"/> what the test changed.
/// </summary>
public sealed class TestDialog
{
    private readonly TestWindow _window;
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
    private Dictionary<string, string> _seen = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource<DialogResult> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ViewNode? _last;

    internal TestDialog(TestWindow window, DialogOptions options)
    {
        _window = window;
        Options = options;
        Collect(options.Content, _seen);
        foreach (var (id, value) in _seen)
        {
            _values[id] = value;
        }
    }

    /// <summary>What the plugin asked for.</summary>
    public DialogOptions Options { get; }

    /// <summary>The dialog's content now, or as it was when it closed.</summary>
    public ViewNode Content => _last ?? _window.GetView(Options.Id) ?? Options.Content;

    /// <summary>
    /// The values the dialog would close with now: what the test changed, except where the plugin set the element's value
    /// again since (as in the IDE, the plugin's new value wins; one it kept leaves the user's).
    /// </summary>
    public IReadOnlyDictionary<string, string> Values
    {
        get
        {
            Sync();
            return _values;
        }
    }

    /// <summary>Whether the dialog closed.</summary>
    public bool IsClosed => _closed.Task.IsCompleted;

    /// <summary>How it closed.</summary>
    public Task<DialogResult> Result => _closed.Task;

    /// <summary>The element <paramref name="elementId"/>, wherever it is in the content.</summary>
    public ViewNode? Find(string elementId) => Find(Content, elementId);

    /// <summary>Changes a text box, check box (<c>true</c>, <c>false</c>), dropdown or a tree item's check box.</summary>
    public async Task ChangeAsync(string elementId, string value)
    {
        Sync(); // what the plugin set before this change is the user's to change
        _values[elementId] = value;
        await RaiseAsync(new ViewEvent(elementId, "change", value)).ConfigureAwait(false);
    }

    /// <summary>Selects in a table or a tree, as its select event gives it.</summary>
    public async Task SelectAsync(string elementId, string value, int? row = null)
    {
        Sync();
        _values[elementId] = value;
        await RaiseAsync(new ViewEvent(elementId, "select", value, row)).ConfigureAwait(false);
    }

    /// <summary>Activates a table's row or a tree's item (a double-click, Enter), as its activate event gives it.</summary>
    public Task ActivateAsync(string elementId, string? value, int? row = null) => RaiseAsync(new ViewEvent(elementId, "activate", value, row));

    /// <summary>Clicks a button or a link in the content.</summary>
    public Task ClickAsync(string elementId) => RaiseAsync(new ViewEvent(elementId, "click"));

    /// <summary>
    /// Presses one of the dialog's buttons: a cancel button closes it as cancelled; another asks the plugin's
    /// <see cref="DialogOptions.OnButton"/>, and closes it unless that says no. Returns whether it closed.
    /// </summary>
    public async Task<bool> PressAsync(string buttonId)
    {
        var button = Options.Buttons.FirstOrDefault(b => b.Id == buttonId) ?? throw new InvalidOperationException($"The dialog '{Options.Id}' has no button '{buttonId}'.");
        if (!button.IsEnabled)
        {
            throw new InvalidOperationException($"The button '{buttonId}' is disabled.");
        }

        if (button.IsCancel)
        {
            Cancel();
            return true;
        }

        var result = new DialogResult(buttonId, new Dictionary<string, string>(Values, StringComparer.Ordinal));
        if (Options.OnButton is { } onButton && !await onButton(result, CancellationToken.None).ConfigureAwait(false))
        {
            return false;
        }

        _closed.TrySetResult(result);
        return true;
    }

    /// <summary>Closes the dialog as cancelled (Escape).</summary>
    public void Cancel() => _closed.TrySetResult(new DialogResult(null, new Dictionary<string, string>(Values, StringComparer.Ordinal)));

    private void Sync()
    {
        if (_last is not null)
        {
            return;
        }

        var now = new Dictionary<string, string>(StringComparer.Ordinal);
        Collect(Content, now);
        foreach (var (id, value) in now)
        {
            if (!_seen.TryGetValue(id, out var before) || before != value)
            {
                _values[id] = value;
            }
        }

        _seen = now;
    }

    /// <summary>The dialog is gone: its content stays as it was.</summary>
    internal void Closed()
    {
        Sync();
        _last = Content;
    }

    private static ViewNode? Find(ViewNode node, string id) =>
        node.Id == id ? node : (node.Children ?? []).Select(child => Find(child, id)).FirstOrDefault(found => found is not null);

    private Task RaiseAsync(ViewEvent viewEvent) => _window.HasViewHandler(Options.Id) ? _window.RaiseViewEventAsync(Options.Id, viewEvent) : Task.CompletedTask;

    private static void Collect(ViewNode node, Dictionary<string, string> values)
    {
        if (node.Id is { } id)
        {
            if (node.Checked is { } isChecked)
            {
                values[id] = isChecked ? "true" : "false";
            }
            else if (node.Value is { } value)
            {
                values[id] = value;
            }
        }

        foreach (var child in node.Children ?? [])
        {
            Collect(child, values);
        }
    }
}

/// <summary>A question the plugin asked with <see cref="IWindow.ShowMessageAsync"/>, and the answer it got.</summary>
public sealed record ShownMessage(MessageOptions Options, string? Chosen);
