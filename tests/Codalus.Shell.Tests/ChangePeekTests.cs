using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using AvaloniaEdit.Rendering;
using Codalus.Shell.Editor;
using Codalus.Shell.Views;

namespace Codalus.Shell.Tests;

/// <summary>
/// The change peek (ADR 0008): a change marker's click, or Peek Change, opens the file's working-tree diff between the
/// editor's lines; Stage Lines stages the change at its caret, Undo Lines puts the index's lines back in the editor as an
/// edit that Ctrl+Z takes back, and either closes it. On a git repository made in a temporary folder.
/// </summary>
public sealed class ChangePeekTests
{
    private const string Original = """
        namespace Greetings;

        public static class Greeter
        {
            // Says hello.
            public static string Greet(string name) => $"Hello from {name}";

            public static string Wave() => "o/";
        }

        """;

    /// <summary>Two changes: line 5 and line 8.</summary>
    private const string TwoChanges = """
        namespace Greetings;

        public static class Greeter
        {
            // Says hi.
            public static string Greet(string name) => $"Hello from {name}";

            public static string Wave() => "\o/";
        }

        """;

    /// <summary>A repository with Greeter.cs committed as <see cref="Original"/>, the file on disk as <paramref name="onDisk"/>, open in an editor with its markers shown.</summary>
    private static async Task<(ShellFixture Fixture, string Folder, string File, CodeEditorDocument Editor)> OpenAsync(string onDisk, int changes)
    {
        var (f, folder, file) = await DiffDocumentTests.RepositoryAsync(Original);
        await File.WriteAllTextAsync(file, onDisk, TestContext.Current.CancellationToken);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var editor = await f.Shell.OpenFileAsync(file);
        await ShellFixture.PumpUntil(() => editor is { Controller: not null, View: not null });
        await ShellFixture.PumpUntil(() => editor!.Controller!.GitMargin.Changes.Count == changes, describe: () => $"{editor!.Controller!.GitMargin.Changes.Count} markers");
        return (f, folder, file, editor!);
    }

    /// <summary>The peek once its diff has loaded and its frame is drawn over the room.</summary>
    private static async Task<DiffView> ShownAsync(ChangePeek peek)
    {
        // Loaded, laid out, and its caret on the change it opened at (Stage Lines and Undo Lines wait for one).
        await ShellFixture.PumpUntil(() => peek.View is { ViewModel.IsLoaded: true } view && view.PeekRows().Count > 0 && peek.Frame is { IsVisible: true, Bounds.Height: > 100 },
            describe: () => $"open {peek.IsOpen}, loaded {peek.View?.ViewModel.IsLoaded}, rows {peek.View?.PeekRows().Count}, frame {peek.Frame?.IsVisible} {peek.Frame?.Bounds}");
        return peek.View!;
    }

    private static double TopOf(TextView view, int line)
    {
        view.EnsureVisualLines();
        return view.GetVisualTopByDocumentLine(line);
    }

    /// <summary>A real click on the change marker of a 1-based line.</summary>
    private static void ClickMarker(ShellFixture f, CodeEditorController editor, int line)
    {
        var text = editor.Editor.TextArea.TextView;
        var y = TopOf(text, line) - text.VerticalOffset + (text.DefaultLineHeight / 2);
        var margin = editor.GitMargin;
        var x = margin.TranslatePoint(new Point(margin.Bounds.Width / 2, 0), f.Window)!.Value.X;
        var at = new Point(x, text.TranslatePoint(new Point(0, y), f.Window)!.Value.Y);
        f.Window.MouseDown(at, MouseButton.Left);
        f.Window.MouseUp(at, MouseButton.Left);
    }

    [AvaloniaFact]
    public async Task A_markers_click_opens_the_diff_between_the_lines_under_its_change_and_another_closes_it()
    {
        var (f, _, _, editor) = await OpenAsync(TwoChanges, changes: 2);
        await using var fixture = f;
        var controller = editor.Controller!;
        var peek = editor.View!.ChangePeek;
        var text = controller.Editor.TextArea.TextView;
        var lineSix = TopOf(text, 6);

        ClickMarker(f, controller, 5);
        var diff = await ShownAsync(peek);
        Assert.Equal(5, peek.Line);
        Assert.True(diff.IsPeek);
        Assert.Equal("Change 1 of 2", diff.CountText);
        Assert.Contains("Stage Lines 5", diff.ToolbarNames);
        Assert.Contains("Undo Lines 5", diff.ToolbarNames);
        Assert.DoesNotContain("Stage All", diff.ToolbarNames);
        Assert.DoesNotContain("Discard All…", diff.ToolbarNames);
        Assert.Contains(diff.ContextMenuEntries(), e => e.Header == "Undo Change");

        // Between the lines: line 6 moved down by the peek's height, and the peek starts right under line 5.
        var frame = peek.Frame!;
        await ShellFixture.PumpUntil(() => Math.Abs(TopOf(text, 6) - lineSix - frame.Bounds.Height) < 1, describe: () => $"line 6 at {TopOf(text, 6)}, was {lineSix}, the peek {frame.Bounds.Height} tall");
        var frameTop = frame.TranslatePoint(default, text)!.Value.Y;
        Assert.Equal(TopOf(text, 5) + text.DefaultLineHeight - text.VerticalOffset, frameTop, 1.0);

        // The second change's marker moves the peek under it; a second click on it closes the peek.
        Assert.True(controller.GitMargin.Click(8));
        diff = await ShownAsync(peek);
        Assert.Equal(8, peek.Line);
        Assert.Equal("Change 2 of 2", diff.CountText);
        Assert.True(controller.GitMargin.Click(8));
        Assert.False(peek.IsOpen);
        await ShellFixture.PumpUntil(() => Math.Abs(TopOf(text, 6) - lineSix) < 1, describe: () => $"line 6 at {TopOf(text, 6)}, was {lineSix}");
        Assert.False(controller.GitMargin.Click(2)); // an unchanged line has no marker
    }

    [AvaloniaFact]
    public async Task The_peek_stays_under_its_line_as_lines_are_added_above_it()
    {
        var (f, _, _, editor) = await OpenAsync(TwoChanges, changes: 2);
        await using var fixture = f;
        var controller = editor.Controller!;
        var peek = editor.View!.ChangePeek;
        var text = controller.Editor.TextArea.TextView;
        Assert.True(controller.GitMargin.Click(8));
        await ShownAsync(peek);

        editor.Model.Text.Insert(0, "// one\n// two\n");
        Assert.Equal(10, peek.Line);
        double Gap() => peek.Frame!.TranslatePoint(default, text)!.Value.Y - (TopOf(text, 10) + text.DefaultLineHeight - text.VerticalOffset);
        await ShellFixture.PumpUntil(() => Math.Abs(Gap()) < 1, describe: () => $"the peek {Gap()} px from line 10's bottom");
        Assert.True(peek.IsOpen);
    }

    [AvaloniaFact]
    public async Task Stage_Lines_stages_only_the_change_at_the_peeks_caret_saving_the_file_first_and_closes_the_peek()
    {
        var (f, folder, file, editor) = await OpenAsync(Original, changes: 0);
        await using var fixture = f;
        var controller = editor.Controller!;
        var peek = editor.View!.ChangePeek;
        editor.Model.Text.Replace(0, editor.Model.Text.TextLength, TwoChanges); // unsaved
        await ShellFixture.PumpUntil(() => controller.GitMargin.Changes.Count == 2, describe: () => $"{controller.GitMargin.Changes.Count} markers");

        Assert.True(controller.GitMargin.Click(8));
        var diff = await ShownAsync(peek);
        Assert.True(diff.ClickToolbarButton("Stage Lines 8"));
        await ShellFixture.PumpUntil(() => !peek.IsOpen);

        var staged = DiffDocumentTests.Git(folder, "diff", "--cached");
        Assert.Contains("\\o/", staged, StringComparison.Ordinal);
        Assert.DoesNotContain("Says hi", staged, StringComparison.Ordinal);
        Assert.False(editor.Model.IsModified);
        Assert.Equal(TwoChanges, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        await ShellFixture.PumpUntil(() => controller.GitMargin.Changes.Count == 1, describe: () => $"{controller.GitMargin.Changes.Count} markers"); // the staged change's marker went
    }

    [AvaloniaFact]
    public async Task Undo_Lines_puts_the_index_lines_back_in_the_editor_without_saving_or_asking_and_Ctrl_Z_brings_them_back()
    {
        var (f, _, file, editor) = await OpenAsync(TwoChanges, changes: 2);
        await using var fixture = f;
        var controller = editor.Controller!;
        var peek = editor.View!.ChangePeek;

        Assert.True(controller.GitMargin.Click(5));
        var diff = await ShownAsync(peek);
        Assert.True(diff.ClickToolbarButton("Undo Lines 5"));
        await ShellFixture.PumpUntil(() => !peek.IsOpen);

        Assert.False(f.Shell.Dialogs.IsOpen);
        Assert.Equal(TwoChanges.Replace("// Says hi.", "// Says hello.", StringComparison.Ordinal), editor.Model.Text.Text);
        Assert.True(editor.Model.IsModified);
        Assert.Equal(TwoChanges, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        await ShellFixture.PumpUntil(() => controller.GitMargin.Changes.Count == 1, describe: () => $"{controller.GitMargin.Changes.Count} markers");

        // One undo step.
        editor.Model.Text.UndoStack.Undo();
        Assert.Equal(TwoChanges, editor.Model.Text.Text);
        await ShellFixture.PumpUntil(() => controller.GitMargin.Changes.Count == 2, describe: () => $"{controller.GitMargin.Changes.Count} markers");
    }

    [AvaloniaFact]
    public async Task Peek_Change_opens_the_peek_at_the_caret_Escape_closes_it_and_a_line_without_changes_says_so()
    {
        var (f, _, _, editor) = await OpenAsync(TwoChanges, changes: 2);
        await using var fixture = f;
        var controller = editor.Controller!;
        var peek = editor.View!.ChangePeek;
        var area = controller.Editor.TextArea;
        area.Caret.Line = 8;
        area.Focus();

        await f.RunAsync("git.peekChange");
        await ShownAsync(peek);
        Assert.Equal(8, peek.Line);
        await ShellFixture.PumpUntil(() => peek.Frame?.IsKeyboardFocusWithin == true, describe: () => "the peek to take the focus");

        f.Window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.False(peek.IsOpen);
        Assert.True(area.IsKeyboardFocusWithin);

        area.Caret.Line = 2;
        await f.RunAsync("git.peekChange");
        Assert.False(peek.IsOpen);
        await ShellFixture.PumpUntil(() => f.Shell.StatusBar.Message == "This line has no changes to peek at.", describe: () => f.Shell.StatusBar.Message ?? "(no message)");
    }
}
