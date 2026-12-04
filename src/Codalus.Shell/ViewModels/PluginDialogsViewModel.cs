using System.Collections.ObjectModel;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.ViewModels;

/// <summary>
/// Plugins' modal dialogs and questions (plugin API 1.6.0), open at the same time and stacked: a dialog's Add… opens
/// another over it, and its question goes over both. Each dims what's under it; only the top one takes the keyboard. They
/// sit under the IDE's own dialogs (<see cref="DialogViewModel"/>), so a confirmation the IDE asks is never hidden.
/// </summary>
public sealed class PluginDialogsViewModel : ObservableObject
{
    public ObservableCollection<PluginDialogViewModel> Open { get; } = [];

    public bool IsOpen => Open.Count > 0;

    /// <summary>The dialog on top, which takes the keyboard.</summary>
    public PluginDialogViewModel? Top => Open.Count > 0 ? Open[^1] : null;

    /// <summary>The buttons' order: the default last (macOS) or first (Windows and Linux). Tests set it.</summary>
    public bool PrimaryLast { get; set; } = DialogViewModel.PrimaryLastOnThisOs;

    /// <summary>A dialog opened (on the UI thread).</summary>
    public event EventHandler<PluginDialogViewModel>? Opened;

    /// <summary>Shows <paramref name="dialog"/> on top until it closes, and returns how it closed.</summary>
    public Task<ShowDialogResult> ShowAsync(PluginDialogViewModel dialog)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            return Ui.RunAsync(() => ShowAsync(dialog)).Unwrap();
        }

        dialog.Order(PrimaryLast);
        dialog.Closing += OnClosing;
        Open.Add(dialog);
        Changed();
        Diagnostics.BenchEvents.BenchEvents.Emit(Diagnostics.BenchEvents.BenchEventNames.DialogShown, [], [("title", dialog.Title)]);
        Opened?.Invoke(this, dialog);
        return dialog.Result;
    }

    /// <summary>The dialog of a plugin's id, if open.</summary>
    public PluginDialogViewModel? Find(string pluginId, string dialogId) =>
        Open.FirstOrDefault(d => d.PluginId == pluginId && d.DialogId == dialogId);

    /// <summary>Closes every dialog as cancelled, top first (the headless IDE, a plugin host that stopped).</summary>
    public void CancelAll()
    {
        foreach (var dialog in Open.Reverse().ToList())
        {
            dialog.Cancel();
        }
    }

    private void OnClosing(object? sender, EventArgs e)
    {
        if (sender is PluginDialogViewModel dialog)
        {
            dialog.Closing -= OnClosing;
            Open.Remove(dialog);
            Changed();
        }
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(Top));
    }
}

/// <summary>
/// One plugin dialog: its title, the plugin's name under it, its content (a declarative view, changed by the plugin while
/// it's open), the values of its elements as the user changes them, and its buttons.
/// </summary>
public sealed class PluginDialogViewModel : ObservableObject, IDisposable
{
    private readonly TaskCompletionSource<ShowDialogResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly IReadOnlyList<DialogButtonDto> _buttons;
    private readonly Func<string, Dictionary<string, string>, CancellationToken, Task<bool>>? _askButton;
    private readonly CancellationTokenSource _closed = new();
    private readonly Dictionary<string, string> _typed = new(StringComparer.Ordinal);
    private Dictionary<string, string> _given = new(StringComparer.Ordinal);
    private ViewNodeDto? _root;
    private bool _isBusy;

    /// <summary>A plugin's dialog (<c>window/showDialog</c>).</summary>
    public PluginDialogViewModel(ShowDialogParams dialog, string source, Func<string, Dictionary<string, string>, CancellationToken, Task<bool>>? askButton)
    {
        PluginId = dialog.PluginId;
        DialogId = dialog.DialogId;
        Title = dialog.Title;
        Context = source;
        Width = dialog.Width;
        _buttons = dialog.Buttons is { Length: > 0 } buttons ? buttons : [new DialogButtonDto("ok", "OK", true, false, true), new DialogButtonDto("cancel", "Cancel", false, true, true)];
        _askButton = dialog.AsksOnButton ? askButton : null;
        Root = dialog.Root;
    }

    /// <summary>A plugin's question (<c>window/showMessage</c>): its message, its detail muted under it, and its answers.</summary>
    public PluginDialogViewModel(ShowMessageParams message, string source)
    {
        PluginId = message.PluginId;
        DialogId = message.DialogId;
        Title = message.Title ?? source;
        Context = message.Title is null ? null : source;
        IsMessage = true;
        Icon = message.Severity switch
        {
            "warning" => "warning",
            "error" => "error",
            _ => "info",
        };
        var answers = message.Buttons is { Length: > 0 } given ? given : ["OK"];
        var defaultAnswer = message.DefaultButton is { } d && answers.Contains(d) ? d : answers[0];
        _buttons = [.. answers.Select(a => new DialogButtonDto(a, a, a == defaultAnswer, false, true))];
        Root = new ViewNodeDto("stack")
        {
            Children =
            [
                new ViewNodeDto("text") { Text = message.Message },
                .. message.Detail is { Length: > 0 } detail ? [new ViewNodeDto("text") { Text = detail, Style = "muted" }] : Array.Empty<ViewNodeDto>(),
            ],
        };
    }

    public string PluginId { get; }

    public string DialogId { get; }

    public string Title { get; }

    /// <summary>The plugin's name under the title (a question titled by its plugin has none).</summary>
    public string? Context { get; }

    public bool HasContext => Context is { Length: > 0 };

    /// <summary>The width the plugin asked for, or null.</summary>
    public double? Width { get; }

    /// <summary>A question (<c>window/showMessage</c>) rather than a dialog: narrower, with an icon.</summary>
    public bool IsMessage { get; }

    /// <summary>A question's icon kind: <c>info</c>, <c>warning</c> or <c>error</c>; null for a dialog.</summary>
    public string? Icon { get; }

    /// <summary>The content, the plugin's latest.</summary>
    public ViewNodeDto? Root
    {
        get => _root;
        set
        {
            var before = _given;
            _given = new Dictionary<string, string>(StringComparer.Ordinal);
            if (value is not null)
            {
                Collect(value, _given);
            }

            // As a view drawn again: a value the plugin changed replaces the user's, one it kept leaves the user's.
            foreach (var id in _typed.Keys.ToList())
            {
                if (!_given.TryGetValue(id, out var now) || !before.TryGetValue(id, out var was) || now != was)
                {
                    if (_given.ContainsKey(id) || before.ContainsKey(id))
                    {
                        _typed.Remove(id);
                    }
                }
            }

            SetField(ref _root, value);
        }
    }

    /// <summary>The buttons in the OS's order (<see cref="Order"/>).</summary>
    public ObservableCollection<DialogButtonViewModel> Buttons { get; } = [];

    /// <summary>The ids of the buttons in <see cref="Buttons"/>, in the same order (tests).</summary>
    public IReadOnlyList<string> ButtonIds { get; private set; } = [];

    /// <summary>The plugin is deciding whether a pressed button closes the dialog: the buttons wait.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                foreach (var button in Buttons)
                {
                    (button.Command as RelayCommand)?.RaiseCanExecuteChanged();
                }
            }
        }
    }

    /// <summary>What the view shows as typed, checked or picked by the user (<see cref="Controls.DeclarativeView.Typed"/>).</summary>
    internal Func<IReadOnlyDictionary<string, string>>? Typed { get; set; }

    /// <summary>Where a plugin's failure to answer a button is written (the plugins' log).</summary>
    public Action<string>? Log { get; init; }

    /// <summary>The elements' values: what the plugin gave, with what the user changed since.</summary>
    public Dictionary<string, string> Values
    {
        get
        {
            var values = new Dictionary<string, string>(_given, StringComparer.Ordinal);
            foreach (var (id, value) in _typed)
            {
                values[id] = value;
            }

            // What's typed in a text box but not committed yet (it commits on Enter or leaving it): Enter presses OK first.
            foreach (var (id, value) in Typed?.Invoke() ?? new Dictionary<string, string>())
            {
                values[id] = value;
            }

            return values;
        }
    }

    public Task<ShowDialogResult> Result => _result.Task;

    /// <summary>The dialog closed (removed from <see cref="PluginDialogsViewModel.Open"/>).</summary>
    public event EventHandler? Closing;

    /// <summary>The header's close button: the same as Escape.</summary>
    public System.Windows.Input.ICommand CancelCommand => new RelayCommand(Cancel);

    /// <summary>Lays the buttons out in the OS's order, the default last on macOS (<see cref="DialogViewModel.Order"/>).</summary>
    internal void Order(bool primaryLast)
    {
        var ids = _buttons.Select(b => b.Id).ToList();
        var ordered = DialogViewModel.Order(ids, DefaultButton?.Id, primaryLast);
        ButtonIds = ordered;
        Buttons.Clear();
        foreach (var id in ordered)
        {
            var button = _buttons.First(b => b.Id == id);
            Buttons.Add(new DialogButtonViewModel(Label(button), button.IsDefault, new RelayCommand(() => Press(button.Id), () => button.IsEnabled && !IsBusy)));
        }
    }

    /// <summary>OK and Cancel in the user's language; a plugin's own buttons as it wrote them.</summary>
    private string Label(DialogButtonDto button) => (button.Id, button.Text, IsMessage) switch
    {
        ("ok", "OK", false) => Localizer.Get("msg.pluginDialogs.ok", "OK"),
        ("cancel", "Cancel", false) => Localizer.Get("msg.pluginDialogs.cancel", "Cancel"),
        _ => button.Text,
    };

    private DialogButtonDto? DefaultButton => _buttons.FirstOrDefault(b => b.IsDefault);

    /// <summary>What the user did in the content: a value to remember (a text box's text, a check box, a selection).</summary>
    public void OnRaised(string id, string kind, string? value, int? row)
    {
        if (id.Length == 0)
        {
            return;
        }

        switch (kind)
        {
            case "change" when value is not null:
                _typed[id] = value;
                break;
            case "select":
                // A tree's ids, a multi-select table's rows (comma-separated), or a table's one row: the element's value format.
                _typed[id] = value ?? row?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                break;
        }
    }

    /// <summary>Enter: the default button, when it can be pressed.</summary>
    public void Accept()
    {
        if (DefaultButton is { IsEnabled: true } button)
        {
            Press(button.Id);
        }
    }

    /// <summary>A button: a cancel button closes the dialog; another closes it unless the plugin keeps it open.</summary>
    public async void Press(string buttonId)
    {
        if (IsBusy || _result.Task.IsCompleted || _buttons.FirstOrDefault(b => b.Id == buttonId) is not { IsEnabled: true } button)
        {
            return;
        }

        if (button.IsCancel)
        {
            Cancel();
            return;
        }

        var values = Values;
        if (_askButton is { } ask)
        {
            IsBusy = true;
            try
            {
                if (!await ask(button.Id, values, _closed.Token).ConfigureAwait(true))
                {
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // A plugin that failed to answer: the dialog stays open, so what the user entered isn't lost.
                Log?.Invoke($"[{PluginId}] dialog {DialogId}: the {button.Id} button failed: {ex.Message}");
                return;
            }
            finally
            {
                IsBusy = false;
            }
        }

        Close(new ShowDialogResult(button.Id, values));
    }

    /// <summary>Escape, the close button, a cancel button, or the plugin's token: closes it with no button.</summary>
    public void Cancel() => Close(new ShowDialogResult(null, Values));

    private void Close(ShowDialogResult result)
    {
        if (!_result.TrySetResult(result))
        {
            return;
        }

        _closed.Cancel();
        Closing?.Invoke(this, EventArgs.Empty);
        Dispose();
    }

    public void Dispose() => _closed.Dispose();

    /// <summary>An element's value as the plugin gave it: a check box's and a tree item's check as <c>true</c> or <c>false</c>, else its value.</summary>
    private static void Collect(ViewNodeDto node, Dictionary<string, string> values)
    {
        if (node.Id is { } id)
        {
            if (node.Checked is { } isChecked && node.Kind is "checkbox" or "item")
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
