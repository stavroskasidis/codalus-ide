using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Codalus.Shell.Editor;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;

namespace Codalus.Shell.Tests;

/// <summary>
/// The in-window dialogs give the focus back when they close (#597): F2's Rename, cancelled with Escape, left the focus
/// on the hidden dialog's name box, so the editor had no caret and none of its keys worked until it was clicked.
/// </summary>
public sealed class DialogFocusTests
{
    private static async Task<CodeEditorController> OpenFocusedAsync(ShellFixture f)
    {
        var file = Path.Combine(f.UserData, "Notes.txt");
        await File.WriteAllTextAsync(file, "alpha beta", TestContext.Current.CancellationToken);
        var document = await f.Shell.OpenFileAsync(file, preview: false);
        Assert.NotNull(document);
        await ShellFixture.PumpUntil(() => document.Controller is not null);
        var editor = document.Controller!;
        editor.Editor.CaretOffset = editor.Model.Text.TextLength;
        editor.Editor.TextArea.Focus();
        ShellFixture.Pump();
        Assert.True(editor.Editor.TextArea.IsKeyboardFocusWithin);
        return editor;
    }

    private static async Task DialogFocusedAsync(ShellFixture f) =>
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen && f.Window.FocusManager?.GetFocusedElement() is Visual focused && focused.FindAncestorOfType<DialogView>() is not null,
            describe: () => $"the focus is on {f.Window.FocusManager?.GetFocusedElement()}, not in the dialog");

    private static string Focused(ShellFixture f) => f.Window.FocusManager?.GetFocusedElement()?.ToString() ?? "nothing";

    [AvaloniaFact]
    public async Task Escape_on_a_dialog_puts_the_focus_back_in_the_editor()
    {
        await using var f = ShellFixture.Create();
        var editor = await OpenFocusedAsync(f);

        // As Rename asks for the new name: the name box takes the focus.
        var renaming = f.Shell.Dialogs.ShowAsync(new DialogRequest("Rename", "New name for 'beta':", ["Preview", "Cancel"]) { Input = "beta" });
        await DialogFocusedAsync(f);

        f.Press(Key.Escape);
        Assert.Null((await renaming.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken)).Button);
        await ShellFixture.PumpUntil(() => editor.Editor.TextArea.IsKeyboardFocusWithin, describe: () => $"the focus is on {Focused(f)}");

        // The caret is live: typing goes into the editor.
        f.Type("!");
        Assert.Equal("alpha beta!", editor.Model.Text.Text);
    }

    [AvaloniaFact]
    public async Task A_dialog_that_leads_to_another_gives_the_focus_back_after_the_last()
    {
        // Rename's name, then its preview: the focus goes back to the editor, not to the first dialog's hidden name box.
        await using var f = ShellFixture.Create();
        var editor = await OpenFocusedAsync(f);

        var name = f.Shell.Dialogs.InputAsync("Rename", "New name for 'beta':", "beta");
        await DialogFocusedAsync(f);
        f.Shell.Dialogs.InputText = "gamma";
        f.Press(Key.Enter);
        Assert.Equal("gamma", await name.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        var preview = f.Shell.Dialogs.ConfirmAsync("Rename 'beta' to 'gamma'", "Changes in 1 file:", "Apply");
        await DialogFocusedAsync(f);
        f.Shell.Dialogs.Cancel();
        Assert.False(await preview.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await ShellFixture.PumpUntil(() => editor.Editor.TextArea.IsKeyboardFocusWithin, describe: () => $"the focus is on {Focused(f)}");
    }

    [AvaloniaFact]
    public async Task A_dialog_asked_for_while_another_is_open_gives_the_focus_back_after_both()
    {
        // The queue: the second opens as the first closes, with no moment between them where none is open.
        await using var f = ShellFixture.Create();
        var editor = await OpenFocusedAsync(f);

        var first = f.Shell.Dialogs.ConfirmAsync("Save Changes", "Save the changes?", "Save");
        await DialogFocusedAsync(f);
        var second = f.Shell.Dialogs.ConfirmAsync("Reload", "The file changed on disk. Reload it?", "Reload");
        f.Shell.Dialogs.Cancel();
        Assert.False(await first.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await DialogFocusedAsync(f);

        f.Press(Key.Escape);
        Assert.False(await second.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        await ShellFixture.PumpUntil(() => editor.Editor.TextArea.IsKeyboardFocusWithin, describe: () => $"the focus is on {Focused(f)}");
    }

    [AvaloniaFact]
    public async Task The_focus_stays_where_the_dialogs_action_moved_it()
    {
        // A dialog's choice that opens something (a tool window, another document) keeps the focus there.
        await using var f = ShellFixture.Create();
        await OpenFocusedAsync(f);

        var asking = f.Shell.Dialogs.ConfirmAsync("Open", "Open the Output window?", "Open");
        await DialogFocusedAsync(f);
        f.Shell.Layout.ShowToolWindow(BuiltIns.OutputWindow, focus: true);
        ShellFixture.Pump();
        var output = f.Window.FocusManager?.GetFocusedElement() as Visual;
        Assert.True(output is not null && output.FindAncestorOfType<DialogView>() is null, $"the focus is on {Focused(f)}");

        f.Shell.Dialogs.Cancel();
        Assert.False(await asking.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        ShellFixture.Pump();
        Assert.Same(output, f.Window.FocusManager?.GetFocusedElement());
    }
}
