using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Editor;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;

namespace Codalus.Shell.Tests;

/// <summary>
/// Plugins' modal dialogs and questions (plugin API 1.6.0) with samples/plugins/HelloWorld, and files read-only on disk:
/// the source control asked first, then the editor's bar and the save's question.
/// </summary>
public sealed class PluginDialogTests
{
    private static string HelloWorld => Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "HelloWorld", "bin", ShellFixture.Configuration, "net10.0");

    private static System.Text.Json.JsonElement Json(string text)
    {
        using var document = System.Text.Json.JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    [AvaloniaFact]
    public async Task A_plugins_dialog_stays_open_with_its_error_then_its_question_goes_over_it()
    {
        await using var f = ShellFixture.Create(builtInPlugins: HelloWorld);
        f.Shell.PluginDialogs.PrimaryLast = false;
        var running = f.ExecuteAsync("hello.greetDialog");
        await ShellFixture.PumpUntil(() => f.Shell.PluginDialogs.IsOpen, seconds: 60);
        var dialog = f.Shell.PluginDialogs.Top!;
        Assert.Equal(("Greet Someone", "Hello World"), (dialog.Title, dialog.Context));
        Assert.Equal(["ok", "cancel"], dialog.ButtonIds);
        Assert.Equal("OK", dialog.Buttons.Single(b => b.IsDefault).Label);
        await ShellFixture.PumpUntil(() => View(f, dialog) is not null);

        // The first input has the focus; OK with no name: the plugin keeps the dialog open and says why.
        var name = Descendants<TextBox>(f, dialog).Single();
        await ShellFixture.PumpUntil(() => name.IsFocused, describe: () => $"the name to have the focus, not {f.Window.FocusManager?.GetFocusedElement()}");
        Press(f, dialog, "ok");
        await ShellFixture.PumpUntil(() => Descendants<TextBlock>(f, dialog).Any(t => t.Text == "A name is needed."), seconds: 30);
        Assert.Same(dialog, f.Shell.PluginDialogs.Top);

        // A name typed (not committed: Enter presses OK first), Politely unchecked, Mars's box checked in the tree.
        name = Descendants<TextBox>(f, dialog).Single();
        name.Text = "Ada";
        Descendants<CheckBox>(f, dialog).Single(c => c.Content as string == "Politely").IsChecked = false;
        Descendants<CheckBox>(f, dialog).Single(c => AutomationProperties.GetName(c) == "Mars").IsChecked = true;
        name.Focus();
        f.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        // The question, in a dialog of its own: the warning icon, its default answer, the plugin's name under the title.
        await ShellFixture.PumpUntil(() => f.Shell.PluginDialogs.Top is { IsMessage: true }, seconds: 30);
        var question = f.Shell.PluginDialogs.Top!;
        Assert.Equal(("Hello World", null, "warning"), (question.Title, question.Context, question.Icon));
        Assert.Equal(["Loudly", "Quietly"], question.ButtonIds);
        Assert.Equal("Quietly", question.Buttons.Single(b => b.IsDefault).Label);
        Assert.Contains(Descendants<TextBlock>(f, question), t => t.Text == "Loudly wakes the neighbors.");
        Press(f, question, "Loudly");

        var result = (await running)!.Value;
        Assert.False(f.Shell.PluginDialogs.IsOpen);
        Assert.Equal("Ada", result.GetProperty("name").GetString());
        Assert.False(result.GetProperty("polite").GetBoolean());
        Assert.Equal(["earth", "mars"], result.GetProperty("planets").EnumerateArray().Select(p => p.GetString()));
        Assert.Equal("Loudly", result.GetProperty("loudness").GetString());

        // Escape cancels: the plugin gets no values.
        running = f.ExecuteAsync("hello.greetDialog");
        await ShellFixture.PumpUntil(() => f.Shell.PluginDialogs.IsOpen, seconds: 30);
        await ShellFixture.PumpUntil(() => Descendants<TextBox>(f, f.Shell.PluginDialogs.Top!).Any(t => t.IsFocused));
        f.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, (await running)!.Value.GetProperty("name").ValueKind);
    }

    [AvaloniaFact]
    public void Dialog_values_follow_the_plugin_unless_the_user_changed_them_since()
    {
        var root = new ViewNodeDto("stack")
        {
            Children =
            [
                new ViewNodeDto("textbox") { Id = "name", Value = "first" },
                new ViewNodeDto("checkbox") { Id = "keep", Checked = true },
                new ViewNodeDto("tree") { Id = "files", Children = [new ViewNodeDto("item") { Id = "a.cs", Checked = false }] },
            ],
        };
        var dialog = new PluginDialogViewModel(new ShowDialogParams("p", "d", "Title", root, [], null, false), "Plugin", null);
        Assert.Equal(new Dictionary<string, string> { ["name"] = "first", ["keep"] = "true", ["a.cs"] = "false" }, dialog.Values);

        dialog.OnRaised("a.cs", "change", "true", null);
        dialog.OnRaised("files", "select", "a.cs", 0);
        Assert.Equal(("true", "a.cs"), (dialog.Values["a.cs"], dialog.Values["files"]));

        // Set again: what the plugin changed wins (the name); what it kept leaves the user's (the check box in the tree).
        dialog.Root = root with { Children = [root.Children![0] with { Value = "second" }, root.Children[1], root.Children[2]] };
        dialog.OnRaised("name", "change", "typed", null);
        Assert.Equal("typed", dialog.Values["name"]);
        dialog.Root = root with { Children = [root.Children![0] with { Value = "third" }, root.Children[1], root.Children[2]] };
        Assert.Equal(("third", "true"), (dialog.Values["name"], dialog.Values["a.cs"]));

        // The default buttons, in the OS's order: OK last on macOS.
        dialog.Order(primaryLast: true);
        Assert.Equal(["cancel", "ok"], dialog.ButtonIds);
    }

    [AvaloniaFact]
    public async Task A_read_only_file_edited_shows_the_bar_and_saving_it_asks_first()
    {
        await using var f = ShellFixture.Create();
        var path = Path.Combine(f.UserData, "notes.txt");
        File.WriteAllText(path, "notes\n");
        new FileInfo(path).IsReadOnly = true;
        var editor = await OpenAsync(f, path);
        var view = editor.Editor.FindAncestorOfType<CodeEditorView>()!;
        Assert.False(view.ShowsReadOnlyBar); // opening it is fine

        // Edited: no source control to ask, so the bar says it's read-only.
        editor.Editor.Document.Insert(0, "more ");
        await ShellFixture.PumpUntil(() => view.ShowsReadOnlyBar);

        // Save asks: Cancel leaves the file as it was and the document modified.
        f.Shell.Dialogs.PrimaryLast = false;
        var saving = f.Shell.SaveActiveDocumentAsync();
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        Assert.Equal("Save of Read-Only File", f.Shell.Dialogs.Title);
        Assert.Equal(["Overwrite", "Save As…", "Cancel"], f.Shell.Dialogs.Buttons.Select(b => b.Label));
        Assert.Equal("Save As…", f.Shell.Dialogs.Buttons.Single(b => b.IsDefault).Label);
        f.Shell.Dialogs.Cancel();
        await saving;
        Assert.Equal("notes\n", File.ReadAllText(path));
        Assert.True(f.Shell.ActiveEditor!.Model.IsModified);

        // Overwrite: made writable, then saved.
        saving = f.Shell.SaveActiveDocumentAsync();
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        f.Shell.Dialogs.Buttons.Single(b => b.Label == "Overwrite").Command.Execute(null);
        await saving;
        Assert.Equal("more notes\n", File.ReadAllText(path));
        Assert.False(new FileInfo(path).IsReadOnly);
        Assert.False(f.Shell.ActiveEditor!.Model.IsModified);
        await ShellFixture.PumpUntil(() => !view.ShowsReadOnlyBar);
    }

    [AvaloniaFact]
    public async Task A_read_only_file_under_a_source_control_is_its_to_make_writable()
    {
        await using var f = ShellFixture.Create(builtInPlugins: HelloWorld);
        var folder = Path.Combine(f.UserData, "workspace");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "a.txt");
        var locked = Path.Combine(folder, "a.locked.txt");
        File.WriteAllText(file, "a\n");
        File.WriteAllText(locked, "locked\n");
        new FileInfo(file).IsReadOnly = true;
        new FileInfo(locked).IsReadOnly = true;
        await f.ExecuteAsync("hello.startScm", Json(System.Text.Json.JsonSerializer.Serialize(folder)));
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.SourceControlFor(file) is not null, seconds: 60);

        // The first edit asks the provider while typing goes on; it checks the file out, so the bar never shows.
        var editor = await OpenAsync(f, file);
        var view = editor.Editor.FindAncestorOfType<CodeEditorView>()!;
        editor.Editor.Document.Insert(0, "b");
        Assert.True(f.Shell.ActiveEditor!.Model.IsPreparingEdit);
        editor.Editor.Document.Insert(1, "c"); // still typing
        await ShellFixture.PumpUntil(() => !f.Shell.ActiveEditor!.Model.IsPreparingEdit, seconds: 30);
        Assert.False(new FileInfo(file).IsReadOnly);
        Assert.False(view.ShowsReadOnlyBar);
        await f.Shell.SaveActiveDocumentAsync();
        Assert.False(f.Shell.Dialogs.IsOpen);
        Assert.Equal("bca\n", File.ReadAllText(file));

        // One the provider keeps read-only: its edits stay in the editor, and the bar says so.
        var lockedEditor = await OpenAsync(f, locked);
        var lockedView = lockedEditor.Editor.FindAncestorOfType<CodeEditorView>()!;
        lockedEditor.Editor.Document.Insert(0, "un");
        await ShellFixture.PumpUntil(() => lockedView.ShowsReadOnlyBar, seconds: 30);
        Assert.True(new FileInfo(locked).IsReadOnly);

        // Make Writable on the bar.
        var makeWritable = lockedView.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Make Writable");
        makeWritable.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await ShellFixture.PumpUntil(() => !lockedView.ShowsReadOnlyBar);
        Assert.False(new FileInfo(locked).IsReadOnly);
    }

    private static async Task<CodeEditorController> OpenAsync(ShellFixture f, string path)
    {
        await f.Shell.OpenFileAsync(path, preview: false, null);
        await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Model.Path == path && f.Shell.ActiveEditor.Controller is not null);
        return f.Shell.ActiveEditor!.Controller!;
    }

    private static PluginDialogView? View(ShellFixture f, PluginDialogViewModel dialog) =>
        f.Window.GetVisualDescendants().OfType<PluginDialogView>().FirstOrDefault(v => v.DataContext == dialog);

    private static IEnumerable<T> Descendants<T>(ShellFixture f, PluginDialogViewModel dialog) =>
        View(f, dialog)?.GetVisualDescendants().OfType<T>() ?? [];

    private static void Press(ShellFixture f, PluginDialogViewModel dialog, string buttonId) =>
        Descendants<Button>(f, dialog).Single(b => AutomationProperties.GetAutomationId(b) == "dialogButton_" + buttonId).Command!.Execute(null);
}
