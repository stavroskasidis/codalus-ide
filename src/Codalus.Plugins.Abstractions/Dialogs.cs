namespace Codalus.Plugins;

/// <summary>
/// A modal dialog a plugin shows with <see cref="IWindow.ShowDialogAsync"/> (since API 1.6.0): a title, content made of the
/// same elements as a declarative view (<see cref="ViewNode"/>), and the IDE's row of buttons. While it is open, the
/// plugin hears what the user does in it with <see cref="IWindow.OnViewEvent"/> and changes it with
/// <see cref="IWindow.SetView"/>, both by <paramref name="Id"/>.
/// </summary>
/// <param name="Id">The dialog's id, unique among the plugin's views and dialogs open at the same time.</param>
/// <param name="Title">The dialog's title.</param>
/// <param name="Content">What it shows.</param>
public sealed record DialogOptions(string Id, string Title, ViewNode Content)
{
    /// <summary>
    /// The buttons, the primary one first (the IDE shows them in the OS's order). Default: OK (the default button) and
    /// Cancel.
    /// </summary>
    public IReadOnlyList<DialogButton> Buttons { get; init; } = [DialogButton.Ok, DialogButton.Cancel];

    /// <summary>The dialog's width in pixels; null for the IDE's (520, wider for wide content).</summary>
    public double? Width { get; init; }

    /// <summary>
    /// Called when the user presses a button that isn't <see cref="DialogButton.IsCancel"/>, with the dialog's values: return
    /// false to keep the dialog open (after showing what's wrong with <see cref="IWindow.SetView"/>), true to close it with
    /// that button. Null: every button closes the dialog.
    /// </summary>
    public Func<DialogResult, CancellationToken, Task<bool>>? OnButton { get; init; }
}

/// <summary>A button of a <see cref="DialogOptions"/> (since API 1.6.0).</summary>
/// <param name="Id">What <see cref="DialogResult.Button"/> says when it's pressed.</param>
/// <param name="Text">Its label; an underscore marks the access key.</param>
public sealed record DialogButton(string Id, string Text)
{
    /// <summary>OK, the default button. The IDE shows it in the user's language.</summary>
    public static DialogButton Ok { get; } = new("ok", "OK") { IsDefault = true };

    /// <summary>Cancel. The IDE shows it in the user's language.</summary>
    public static DialogButton Cancel { get; } = new("cancel", "Cancel") { IsCancel = true };

    /// <summary>Enter presses it, and it is drawn as the primary button.</summary>
    public bool IsDefault { get; init; }

    /// <summary>It closes the dialog as Escape does, without asking <see cref="DialogOptions.OnButton"/>.</summary>
    public bool IsCancel { get; init; }

    /// <summary>Whether it can be pressed.</summary>
    public bool IsEnabled { get; init; } = true;
}

/// <summary>How a dialog closed (since API 1.6.0).</summary>
/// <param name="Button">The button's id; null when it was cancelled (Escape, its close button, a cancel button, or the token).</param>
/// <param name="Values">
/// The values of its elements, by id: a text box's text, a check box's <c>true</c> or <c>false</c>, a drop-down's option, and
/// a table's or a tree's selection as its select event gives it.
/// </param>
public sealed record DialogResult(string? Button, IReadOnlyDictionary<string, string> Values)
{
    /// <summary>An element's value, or null when it has none.</summary>
    public string? Value(string elementId) => Values.TryGetValue(elementId, out var value) ? value : null;

    /// <summary>A check box's value.</summary>
    public bool IsChecked(string elementId) => Value(elementId) == "true";
}

/// <summary>A question <see cref="IWindow.ShowMessageAsync"/> asks in a modal dialog (since API 1.6.0).</summary>
/// <param name="Message">The question or the message, a sentence or two.</param>
/// <param name="Buttons">The answers, the primary one first (the IDE shows them in the OS's order).</param>
public sealed record MessageOptions(string Message, IReadOnlyList<string> Buttons)
{
    /// <summary>The dialog's title; null for the plugin's name.</summary>
    public string? Title { get; init; }

    /// <summary>More text under the message (muted).</summary>
    public string? Detail { get; init; }

    /// <summary>The icon: information, a warning or an error.</summary>
    public NotificationSeverity Severity { get; init; } = NotificationSeverity.Info;

    /// <summary>The answer Enter gives; null for the first.</summary>
    public string? DefaultButton { get; init; }
}
