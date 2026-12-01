using System.Collections.ObjectModel;
using System.Windows.Input;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.ViewModels;

/// <summary>What a dialog asks: a message, optional text input with validation, and buttons.</summary>
public sealed record DialogRequest(string Title, string Message, IReadOnlyList<string> Buttons)
{
    /// <summary>The button chosen with Enter. Defaults to the first one.</summary>
    public string? DefaultButton { get; init; }

    /// <summary>Shows a text box with this initial text (null: no input).</summary>
    public string? Input { get; init; }

    /// <summary>Selects this range of <see cref="Input"/> initially (e.g. the name without extension).</summary>
    public (int Start, int Length)? InputSelection { get; init; }

    /// <summary>Returns an error for invalid input, which disables the default button.</summary>
    public Func<string, string?>? Validate { get; init; }

    public bool IsDanger { get; init; }

    /// <summary>Monospace lines shown in a scrollable box (previews of changes, colored by <see cref="DetailLine.Kind"/>).</summary>
    public IReadOnlyList<DetailLine>? Details { get; init; }

    /// <summary>A checklist (members to generate, parameters to keep…); null: none (M12b refactoring options).</summary>
    public IReadOnlyList<DialogChoice>? Choices { get; init; }

    /// <summary>The checklist's items can be moved up and down (Change Signature).</summary>
    public bool Reorderable { get; init; }

    /// <summary>The input is a secret: masked as it is typed (askpass's passwords and passphrases, M13b).</summary>
    public bool IsPassword { get; init; }

    /// <summary>
    /// The input is a path on this computer: a Browse button beside it opens the OS's folder or file picker where the
    /// typed path is, as a <see cref="Controls.PathBox"/> does (the maintainer's 0.5 review); null: no button.
    /// </summary>
    public Controls.PathKind? Browse { get; init; }

    /// <summary>The folder a relative path in the input is read from, and a browsed one inside it written relative to (a project's), or null.</summary>
    public string? BrowseFolder { get; init; }

    /// <summary>The header's icon (an <see cref="Controls.Icon"/> kind, in the command's color on a tile; M34h); null: a dangerous one gets the warning icon, others none.</summary>
    public string? Icon { get; init; }

    /// <summary>A muted line under the title saying what the dialog acts on (the type and file; M34h), or null.</summary>
    public string? Context { get; init; }

    /// <summary>
    /// One check box with its own note and list under it (Delete's "Also delete origin/x on the server", D38's P7), drawn as
    /// a single choice rather than <see cref="Choices"/>' checklist; its id is in <see cref="DialogResult.Checked"/> when checked.
    /// </summary>
    public DialogOption? Option { get; init; }

    /// <summary>
    /// Ways to do it, one picked (Install .NET's: the .pkg, dotnet-install, the distribution's package…): radio buttons,
    /// each with what it does, its command and its note; the picked one's id is in <see cref="DialogResult.Checked"/>.
    /// </summary>
    public IReadOnlyList<DialogAlternative>? Alternatives { get; init; }
}

/// <summary>One way of a dialog's <see cref="DialogRequest.Alternatives"/>: its name, and under it what it does, its command and a note.</summary>
public sealed record DialogAlternative(string Id, string Label, bool Selected)
{
    public string? Description { get; init; }

    /// <summary>The command it runs, in the editor's font.</summary>
    public string? Command { get; init; }

    /// <summary>What to know before picking it, with <see cref="NoteIcon"/>.</summary>
    public string? Note { get; init; }

    /// <summary>The note's icon (an <see cref="Controls.Icon"/> kind): the warning icon, or <c>check</c> for good news (Checkout's "No conflicts expected").</summary>
    public string NoteIcon { get; init; } = "warning";
}

/// <summary>A radio button of the dialog's alternatives.</summary>
public sealed class DialogAlternativeViewModel(DialogAlternative alternative) : ObservableObject
{
    private bool _isSelected = alternative.Selected;

    public string Id { get; } = alternative.Id;

    public string Label { get; } = alternative.Label;

    public string? Description { get; } = alternative.Description;

    public bool HasDescription => Description is { Length: > 0 };

    public string? Command { get; } = alternative.Command;

    public bool HasCommand => Command is { Length: > 0 };

    public string? Note { get; } = alternative.Note;

    public bool HasNote => Note is { Length: > 0 };

    public string NoteIcon { get; } = alternative.NoteIcon;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }
}

/// <summary>A dialog's single check box: its note (wrapped under it) and lines (a list in the editor's font), and whether it can change.</summary>
public sealed record DialogOption(string Id, string Label, bool Checked)
{
    public string? Note { get; init; }

    public IReadOnlyList<DetailLine>? Lines { get; init; }

    public bool IsEnabled { get; init; } = true;
}

/// <summary>An item of a dialog's checklist.</summary>
public sealed record DialogChoice(string Id, string Label, bool Checked, string? Detail = null)
{
    /// <summary>The member's icon (an <see cref="Controls.Icon"/> kind) before its label, or null.</summary>
    public string? Icon { get; init; }

    /// <summary>
    /// How deep the row is in a tree of rows (the save-changes dialog's solution, folders, projects and files): its
    /// indent, 16 px a level; 0 for a flat list.
    /// </summary>
    public int Level { get; init; }

    /// <summary>
    /// The row has a check box; false for a row that only groups the ones under it (a project in the save-changes tree).
    /// Select all, the count and <see cref="DialogResult.Checked"/> count only the rows that have one.
    /// </summary>
    public bool Checkable { get; init; } = true;

    /// <summary>The label is code (a member, a parameter) in the editor's font; false for names in the UI's (files, projects).</summary>
    public bool IsCode { get; init; } = true;
}

/// <summary>A checklist row in the dialog.</summary>
public sealed class DialogChoiceViewModel(DialogChoice choice) : ObservableObject
{
    private bool _isChecked = choice.Checked && choice.Checkable;

    public string Id { get; } = choice.Id;

    public string Label { get; } = choice.Label;

    public string? Detail { get; } = choice.Detail;

    public bool HasDetail => Detail is { Length: > 0 };

    public string? Icon { get; } = choice.Icon;

    public bool HasIcon => Icon is { Length: > 0 };

    /// <summary>The row's indent in a tree (<see cref="DialogChoice.Level"/>).</summary>
    public Avalonia.Thickness Indent { get; } = new(choice.Level * 16, 0, 0, 0);

    public bool Checkable { get; } = choice.Checkable;

    public bool IsCode { get; } = choice.IsCode;

    public bool IsChecked
    {
        get => _isChecked;
        set => SetField(ref _isChecked, value && Checkable);
    }
}

/// <summary>A line of a dialog's details. <see cref="Kind"/> is <c>added</c>, <c>removed</c>, <c>header</c>, <c>note</c> or null.</summary>
public sealed record DetailLine(string Text, string? Kind = null)
{
    /// <summary>A note about the changes (Convert to SDK-Style's, M43a): wrapped text above them, not a line of code.</summary>
    public bool IsNote => Kind == "note";

    public bool IsAdded => Kind == "added";

    public bool IsRemoved => Kind == "removed";

    public bool IsHeader => Kind == "header";
}

/// <summary>The choice (null: cancelled), the entered text, and the checked checklist items' ids in their order.</summary>
public sealed record DialogResult(string? Button, string? Input)
{
    public IReadOnlyList<string> Checked { get; init; } = [];
}

public sealed class DialogButtonViewModel(string label, bool isDefault, ICommand command)
{
    public string Label { get; } = label;

    /// <summary>The default button (Enter): the dialog's one primary, drawn with the accent.</summary>
    public bool IsDefault { get; } = isDefault;

    public ICommand Command { get; } = command;
}

/// <summary>
/// One in-window modal dialog at a time (confirmations, names, the trust prompt). Requests made while one is open
/// wait for it to close. Its buttons show in the OS's order (M34h and D38, docs/design/controls.md): the request lists
/// them primary first, as Windows and Linux show them; macOS puts the default button last (<see cref="Order"/>).
/// </summary>
public sealed class DialogViewModel : ObservableObject
{
    /// <summary>Whether this OS puts a dialog's primary button last (macOS) rather than first (Windows, Linux).</summary>
    public static bool PrimaryLastOnThisOs => OperatingSystem.IsMacOS();

    private Task _queue = Task.CompletedTask;
    private TaskCompletionSource<DialogResult>? _pending;
    private DialogRequest? _request;
    private string _input = string.Empty;
    private string? _error;

    public DialogRequest? Request
    {
        get => _request;
        private set
        {
            if (SetField(ref _request, value))
            {
                OnPropertyChanged(nameof(IsOpen));
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Message));
                OnPropertyChanged(nameof(HasInput));
                OnPropertyChanged(nameof(CanBrowse));
                OnPropertyChanged(nameof(PasswordChar));
                OnPropertyChanged(nameof(Details));
                OnPropertyChanged(nameof(HasDetails));
                OnPropertyChanged(nameof(Notes));
                OnPropertyChanged(nameof(HasNotes));
                OnPropertyChanged(nameof(Changes));
                OnPropertyChanged(nameof(HasChanges));
                OnPropertyChanged(nameof(Icon));
                OnPropertyChanged(nameof(HasIcon));
                OnPropertyChanged(nameof(IconTone));
                OnPropertyChanged(nameof(IsInfoTone));
                OnPropertyChanged(nameof(IsWarningTone));
                OnPropertyChanged(nameof(IsSuccessTone));
                OnPropertyChanged(nameof(IsErrorTone));
                OnPropertyChanged(nameof(Context));
                OnPropertyChanged(nameof(HasContext));
                OnPropertyChanged(nameof(ShowsMoveHint));
                OnPropertyChanged(nameof(HasOption));
                OnPropertyChanged(nameof(OptionLabel));
                OnPropertyChanged(nameof(OptionEnabled));
                OnPropertyChanged(nameof(OptionNote));
                OnPropertyChanged(nameof(HasOptionNote));
                OnPropertyChanged(nameof(OptionLines));
                OnPropertyChanged(nameof(HasOptionLines));
            }
        }
    }

    private bool _optionChecked;

    /// <summary>The request has a single check box (<see cref="DialogRequest.Option"/>).</summary>
    public bool HasOption => _request?.Option is not null;

    public string OptionLabel => _request?.Option?.Label ?? string.Empty;

    public bool OptionEnabled => _request?.Option?.IsEnabled ?? false;

    public bool OptionChecked
    {
        get => _optionChecked;
        set => SetField(ref _optionChecked, value);
    }

    public string? OptionNote => _request?.Option?.Note;

    public bool HasOptionNote => _request?.Option?.Note is { Length: > 0 };

    public IReadOnlyList<DetailLine> OptionLines => _request?.Option?.Lines ?? [];

    public bool HasOptionLines => _request?.Option?.Lines is { Count: > 0 };

    /// <summary>
    /// The buttons in the OS's order (D38, question 1): as the request lists them (primary first) on Windows and Linux; with
    /// <paramref name="primaryLast"/> (macOS), the default button goes to the trailing edge and the others keep the reverse
    /// of their order before it, so [Cancel] [Rename] for a request whose primary is the default, and [Delete] [Cancel] for
    /// one whose default is Cancel: a destructive action never takes the place where the Mac keeps its default button.
    /// </summary>
    public static IReadOnlyList<string> Order(IReadOnlyList<string> buttons, string? defaultButton, bool primaryLast) =>
        !primaryLast ? buttons : [.. buttons.Where(b => b != defaultButton).Reverse(), .. buttons.Where(b => b == defaultButton)];

    /// <summary>The buttons' order: the default last (macOS, <see cref="Order"/>) or as listed (Windows and Linux). Tests set it.</summary>
    public bool PrimaryLast { get; set; } = PrimaryLastOnThisOs;

    /// <summary>The header's icon kind: the request's, the warning icon for a dangerous one, or null.</summary>
    public string? Icon => _request?.Icon ?? (_request?.IsDanger == true ? "warning" : null);

    public bool HasIcon => Icon is not null;

    /// <summary>The icon tile's tint, from the icon's palette color: <c>warning</c> (yellow, orange, tan), <c>success</c>, <c>error</c> or <c>info</c>.</summary>
    public string IconTone => Icon is not { } icon ? "info" : Controls.CommandIcons.ColorOf(icon) switch
    {
        "yellow" or "orange" or "folder" => "warning",
        "green" => "success",
        "red" => "error",
        _ => "info",
    };

    public bool IsInfoTone => IconTone == "info";

    public bool IsWarningTone => IconTone == "warning";

    public bool IsSuccessTone => IconTone == "success";

    public bool IsErrorTone => IconTone == "error";

    public string? Context => _request?.Context;

    public bool HasContext => _request?.Context is { Length: > 0 };

    /// <summary>The footer's hint names Alt+Up and Alt+Down when the checklist can be reordered.</summary>
    public bool ShowsMoveHint => _request?.Reorderable == true && HasChoices;

    public bool IsOpen => _request is not null;

    public string Title => _request?.Title ?? string.Empty;

    public string Message => _request?.Message ?? string.Empty;

    public bool HasInput => _request?.Input is not null;

    /// <summary>The input is a path, with a Browse button (<see cref="DialogRequest.Browse"/>).</summary>
    public bool CanBrowse => HasInput && _request?.Browse is not null;

    /// <summary>Asks for the path in place of the OS's picker (tests): the kind and the folder to start in.</summary>
    internal Func<Controls.PathKind, string?, Task<string?>>? Picker { get; set; }

    /// <summary>The input's mask: a dot for passwords and passphrases (askpass, M13b), none otherwise.</summary>
    public char PasswordChar => _request?.IsPassword == true ? '●' : '\0';

    public IReadOnlyList<DetailLine> Details => _request?.Details ?? [];

    public bool HasDetails => _request?.Details is { Count: > 0 };

    /// <summary>The details' notes (<see cref="DetailLine.IsNote"/>): prose, wrapped above the changes (M34g on M43).</summary>
    public IReadOnlyList<DetailLine> Notes => [.. Details.Where(d => d.IsNote)];

    public bool HasNotes => Details.Any(d => d.IsNote);

    /// <summary>The details' other lines: the changes, in monospace, scrolling sideways.</summary>
    public IReadOnlyList<DetailLine> Changes => [.. Details.Where(d => !d.IsNote)];

    public bool HasChanges => Details.Any(d => !d.IsNote);

    public ObservableCollection<DialogButtonViewModel> Buttons { get; } = [];

    /// <summary>The checklist (refactoring options).</summary>
    public ObservableCollection<DialogChoiceViewModel> Choices { get; } = [];

    public bool HasChoices => Choices.Count > 0;

    /// <summary>The checklist has rows with a check box: its header (Select all, the count) and the footer's Space hint show.</summary>
    public bool HasCheckableChoices => Choices.Any(c => c.Checkable);

    /// <summary>The ways to pick one of (<see cref="DialogRequest.Alternatives"/>).</summary>
    public ObservableCollection<DialogAlternativeViewModel> Alternatives { get; } = [];

    public bool HasAlternatives => Alternatives.Count > 0;

    /// <summary>
    /// The checklist's Select all: true when every item is checked, false when none, null (mixed) otherwise. Checking it
    /// checks all; unchecking it unchecks all, except from mixed, which checks all (as a click on a mixed box expects).
    /// </summary>
    public bool? AllChecked
    {
        get => !HasCheckableChoices || Checkables.All(c => !c.IsChecked) ? false : Checkables.All(c => c.IsChecked) ? true : null;
        set
        {
            var check = value == true || (value == false && AllChecked is null);
            foreach (var choice in Checkables)
            {
                choice.IsChecked = check;
            }

            OnPropertyChanged();
        }
    }

    /// <summary>How many items are checked: "2 of 4".</summary>
    public string CheckedSummary => Localizer.Format("dialog.checkedOfTotal", "{0} of {1}", Checkables.Count(c => c.IsChecked), Checkables.Count());

    /// <summary>The checklist's rows that have a check box.</summary>
    private IEnumerable<DialogChoiceViewModel> Checkables => Choices.Where(c => c.Checkable);

    public bool Reorderable => _request?.Reorderable == true;

    private DialogChoiceViewModel? _selectedChoice;

    public DialogChoiceViewModel? SelectedChoice
    {
        get => _selectedChoice;
        set => SetField(ref _selectedChoice, value);
    }

    /// <summary>Moves the selected checklist item up (-1) or down (+1).</summary>
    public void MoveChoice(int direction)
    {
        if (_selectedChoice is not { } choice)
        {
            return;
        }

        var index = Choices.IndexOf(choice);
        var target = index + direction;
        if (index >= 0 && target >= 0 && target < Choices.Count)
        {
            Choices.Move(index, target);
            SelectedChoice = choice;
        }
    }

    public ICommand MoveUpCommand => new RelayCommand(() => MoveChoice(-1));

    public ICommand MoveDownCommand => new RelayCommand(() => MoveChoice(1));

    public string InputText
    {
        get => _input;
        set
        {
            if (SetField(ref _input, value ?? string.Empty))
            {
                Error = _request?.Validate?.Invoke(_input);
            }
        }
    }

    public string? Error
    {
        get => _error;
        private set
        {
            if (SetField(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => _error is not null;

    public event EventHandler? Opened;

    public event EventHandler? Closed;

    /// <summary>
    /// Shows <paramref name="request"/> once earlier dialogs have closed. Asked for off the UI thread (a service's callback
    /// after its own awaits, as the remote debugger's consent to copy it), it is queued and shown from the UI thread: the
    /// dialog's buttons and rows are bound to its view, and changed from another thread they were laid out twice (PR #577's
    /// CI: Copy, Cancel, Copy, Cancel) or the layout threw.
    /// </summary>
    public Task<DialogResult> ShowAsync(DialogRequest request)
    {
        if (!Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            return Ui.RunAsync(() => ShowAsync(request)).Unwrap();
        }

        var previous = _queue;
        var shown = ShowAfterAsync(previous, request);
        _queue = shown;
        return shown;
    }

    private async Task<DialogResult> ShowAfterAsync(Task previous, DialogRequest request)
    {
        // The earlier dialog's failure is its own caller's: this one still shows. Awaiting it as it was rethrew that failure
        // into every dialog after it (a smoke run's 40 steps after one dialog failed, PR #577's first run).
        await previous.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        try
        {
            _pending = new TaskCompletionSource<DialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            _input = request.Input ?? string.Empty;
            OnPropertyChanged(nameof(InputText));
            Request = request;
            Diagnostics.BenchEvents.BenchEvents.Emit(Diagnostics.BenchEvents.BenchEventNames.DialogShown, [], [("title", request.Title)]);
            Error = request.Validate?.Invoke(_input);
            Buttons.Clear();
            OptionChecked = request.Option?.Checked ?? false;
            foreach (var label in Order(request.Buttons, DefaultButton, PrimaryLast))
            {
                Buttons.Add(new DialogButtonViewModel(label, label == DefaultButton, new RelayCommand(() => Choose(label))));
            }

            Choices.Clear();
            foreach (var choice in request.Choices ?? [])
            {
                var row = new DialogChoiceViewModel(choice);
                row.PropertyChanged += OnChoiceChanged;
                Choices.Add(row);
            }

            SelectedChoice = Choices.FirstOrDefault(c => c.Checkable); // a tree's first file, not its solution; none where nothing checks
            Alternatives.Clear();
            foreach (var alternative in request.Alternatives ?? [])
            {
                var row = new DialogAlternativeViewModel(alternative);
                row.PropertyChanged += OnAlternativeChanged;
                Alternatives.Add(row);
            }

            if (Alternatives.Count > 0 && !Alternatives.Any(a => a.IsSelected))
            {
                Alternatives[0].IsSelected = true;
            }

            OnPropertyChanged(nameof(HasAlternatives));
            OnPropertyChanged(nameof(HasChoices));
            OnPropertyChanged(nameof(HasCheckableChoices));
            OnPropertyChanged(nameof(Reorderable));
            OnPropertyChanged(nameof(ShowsMoveHint));
            OnPropertyChanged(nameof(AllChecked));
            OnPropertyChanged(nameof(CheckedSummary));
            Opened?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            // A request that fails as it opens (its validation, or a view laying it out, throwing) closes again rather than
            // stay open half shown, and its caller gets the failure.
            Close(new DialogResult(null, null));
            throw;
        }

        return await _pending.Task.ConfigureAwait(true);
    }

    private void OnChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DialogChoiceViewModel.IsChecked))
        {
            OnPropertyChanged(nameof(AllChecked));
            OnPropertyChanged(nameof(CheckedSummary));
        }
    }

    /// <summary>One way picked at a time: picking one unpicks the others (as the radio buttons show it).</summary>
    private void OnAlternativeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DialogAlternativeViewModel.IsSelected) && sender is DialogAlternativeViewModel { IsSelected: true } picked)
        {
            foreach (var other in Alternatives.Where(a => a != picked && a.IsSelected))
            {
                other.IsSelected = false;
            }
        }
    }

    /// <summary>Space on the checklist: checks or unchecks the selected item.</summary>
    public void ToggleSelectedChoice()
    {
        if (_selectedChoice is { Checkable: true } choice)
        {
            choice.IsChecked = !choice.IsChecked;
        }
    }

    private string? DefaultButton => _request?.DefaultButton ?? (_request is { Buttons.Count: > 0 } r ? r.Buttons[0] : null);

    /// <summary>Enter: the default button, unless the input is invalid.</summary>
    public void Accept()
    {
        if (DefaultButton is { } button)
        {
            Choose(button);
        }
    }

    public void Cancel() => Close(new DialogResult(null, null));

    /// <summary>The header's close button: the same as Escape.</summary>
    public ICommand CancelCommand => new RelayCommand(Cancel);

    private void Choose(string button)
    {
        if (HasError && button == DefaultButton)
        {
            return;
        }

        IEnumerable<string> option = _request?.Option is { } single && _optionChecked ? [single.Id] : [];
        Close(new DialogResult(button, HasInput ? _input : null) { Checked = [.. Choices.Where(c => c.IsChecked).Select(c => c.Id), .. option, .. Alternatives.Where(a => a.IsSelected).Select(a => a.Id)] });
    }

    private void Close(DialogResult result)
    {
        if (_pending is not { } pending)
        {
            return;
        }

        _pending = null;
        Request = null;
        Buttons.Clear();
        foreach (var choice in Choices)
        {
            choice.PropertyChanged -= OnChoiceChanged;
        }

        Choices.Clear();
        foreach (var alternative in Alternatives)
        {
            alternative.PropertyChanged -= OnAlternativeChanged;
        }

        Alternatives.Clear();
        OnPropertyChanged(nameof(HasChoices));
        OnPropertyChanged(nameof(HasCheckableChoices));
        OnPropertyChanged(nameof(HasAlternatives));
        Closed?.Invoke(this, EventArgs.Empty);
        pending.TrySetResult(result);
    }

    // ------------------------------------------------------------------ common dialogs

    // TODO(issue): D38's question 1 makes a destructive action a plain button with Cancel the default (Discard, Delete, as
    // ui-guidelines.md now says); ConfirmAsync(danger: true)'s callers (Solution Explorer's Delete and Remove, Remove
    // Connection, Uninstall Template Package and others) still make the action the accented default, so Enter deletes there.
    public async Task<bool> ConfirmAsync(string title, string message, string action, bool danger = false) =>
        (await ShowAsync(new DialogRequest(title, message, [action, "Cancel"]) { IsDanger = danger }).ConfigureAwait(true)).Button == action;

    public async Task<string?> InputAsync(string title, string message, string initial, Func<string, string?>? validate = null, (int, int)? selection = null, Controls.PathKind? browse = null, string? browseFolder = null)
    {
        var result = await ShowAsync(new DialogRequest(title, message, ["OK", "Cancel"]) { Input = initial, Validate = validate, InputSelection = selection, Browse = browse, BrowseFolder = browseFolder }).ConfigureAwait(true);
        return result.Button == "OK" ? result.Input : null;
    }
}
