using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Codalus.Shell.Editor;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Git;

namespace Codalus.Shell.Tests;

/// <summary>
/// Editing in a diff (ADR 0008, D58): a side whose text is a file of the working tree is the file's own buffer, with
/// the editor's Find, context menu, Save and undo stack; every other side stays read-only.
/// </summary>
public sealed class DiffEditingTests
{
    [AvaloniaFact]
    public async Task The_working_tree_side_is_the_file_itself_and_the_index_side_stays_read_only()
    {
        var (f, _, file) = await DiffDocumentTests.RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, DiffDocumentTests.TwoChanges, TestContext.Current.CancellationToken);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await DiffDocumentTests.OpenDiffViewAsync(f, file, staged: false);
        await ShellFixture.PumpUntil(() => view.IsLive(DiffPaneSide.New));

        Assert.False(view.IsLive(DiffPaneSide.Old));
        Assert.True(view.EditorOf(DiffPaneSide.Old).IsReadOnly);
        Assert.False(view.EditorOf(DiffPaneSide.New).IsReadOnly);
        Assert.NotNull(view.ControllerOf(DiffPaneSide.New));
        Assert.Null(view.ControllerOf(DiffPaneSide.Old));

        // The side's text is the file's own buffer: no filler lines in it, and its document is the one an editor tab
        // on the same file would show.
        var model = view.ControllerOf(DiffPaneSide.New)!.Model;
        Assert.Equal(DiffDocumentTests.TwoChanges, model.Text.Text);
        Assert.Same(model.Text, view.EditorOf(DiffPaneSide.New).Document);
        Assert.Equal(view.ViewModel.NewLines.Count, model.Text.LineCount - 1); // the empty line after the last newline
    }

    [AvaloniaFact]
    public async Task Typing_in_the_working_tree_side_edits_the_file_marks_the_tab_and_Save_writes_it()
    {
        var (f, _, file) = await DiffDocumentTests.RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, DiffDocumentTests.TwoChanges, TestContext.Current.CancellationToken);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await DiffDocumentTests.OpenDiffViewAsync(f, file, staged: false);
        await ShellFixture.PumpUntil(() => view.IsLive(DiffPaneSide.New));
        var document = f.Shell.Layout.Documents.OfType<DiffDocument>().Single();
        var model = view.ControllerOf(DiffPaneSide.New)!.Model;

        // Typed in the pane, as in an editor: the keys reach the file's buffer and the tab takes the editor's dot.
        var editor = view.EditorOf(DiffPaneSide.New);
        editor.TextArea.Focus();
        editor.TextArea.Caret.Offset = 0;
        f.Window.KeyTextInput("// typed\n");
        await ShellFixture.PumpUntil(() => model.IsModified);
        Assert.StartsWith("// typed", model.Text.Text, StringComparison.Ordinal);
        Assert.True(document.IsModified);
        Assert.EndsWith("●", document.Title, StringComparison.Ordinal);

        // The pane is an editor for the key bindings and the commands: Find opens in it, Save writes the file.
        Assert.Equal(true, f.Shell.Workbench.Context.GetValue("editorTextFocus"));
        Assert.Equal(true, f.Shell.Workbench.Context.GetValue("diffCanSave"));
        await f.RunAsync("editor.action.find");
        Assert.True(view.IsFindOpen(DiffPaneSide.New));

        await f.RunAsync("file.save");
        await ShellFixture.PumpUntil(() => !model.IsModified);
        Assert.StartsWith("// typed", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.False(document.IsModified);
        Assert.DoesNotContain('●', document.Title);

        // And the sides line up again by themselves: the typed line is a change of its own (D45 question 11, D58).
        await ShellFixture.PumpUntil(() => view.ViewModel.Changes.Count == 3);
        Assert.Equal((0, 1), view.NumbersAt(DiffPaneSide.New, 1));
    }

    [AvaloniaFact]
    public async Task A_sides_menu_carries_the_diffs_items_and_the_editors()
    {
        var (f, _, file) = await DiffDocumentTests.RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, DiffDocumentTests.TwoChanges, TestContext.Current.CancellationToken);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await DiffDocumentTests.OpenDiffViewAsync(f, file, staged: false);
        await ShellFixture.PumpUntil(() => view.IsLive(DiffPaneSide.New));

        // The index side keeps the diff's menu alone; the working tree's side adds the editor's own items after it.
        var index = view.ContextMenuEntries(DiffPaneSide.Old).Select(e => e.Header).ToList();
        var working = view.ContextMenuEntries(DiffPaneSide.New).Select(e => e.Header).ToList();
        Assert.Equal(index, working.Take(index.Count));
        Assert.True(working.Count > index.Count, string.Join(", ", working));
        Assert.Contains("Go to Definition", working);
    }

    [AvaloniaFact]
    public async Task The_staged_side_a_commit_and_the_change_peek_stay_read_only()
    {
        var (f, folder, file) = await DiffDocumentTests.RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, DiffDocumentTests.TwoChanges, TestContext.Current.CancellationToken);
        DiffDocumentTests.Git(folder, "add", ".");
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);

        // Staged: HEAD against the index, neither of them a file of the working tree.
        var staged = await DiffDocumentTests.OpenDiffViewAsync(f, file, staged: true);
        await ShellFixture.PumpUntil(() => staged.ViewModel.State == DiffState.Lines);
        Assert.False(staged.ViewModel.HasLiveSide);
        Assert.True(staged.EditorOf(DiffPaneSide.New).IsReadOnly);
        Assert.Equal(false, f.Shell.Workbench.Context.GetValue("diffCanSave"));

        // The editor's change peek edits the buffer with Undo instead (ADR 0008), so its own sides stay read-only.
        var peek = new DiffViewModel(f.Shell.Git.ServiceFor(file), file, staged: false) { UndoesInBuffer = true, Services = f.Shell.DiffServices };
        await peek.LoadAsync();
        Assert.False(peek.HasLiveSide);
    }

    [AvaloniaFact]
    public async Task Closing_the_diff_asks_to_save_only_when_no_other_view_is_left()
    {
        var (f, _, file) = await DiffDocumentTests.RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, DiffDocumentTests.TwoChanges, TestContext.Current.CancellationToken);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await DiffDocumentTests.OpenDiffViewAsync(f, file, staged: false);
        await ShellFixture.PumpUntil(() => view.IsLive(DiffPaneSide.New));
        var document = f.Shell.Layout.Documents.OfType<DiffDocument>().Single();
        var model = view.ControllerOf(DiffPaneSide.New)!.Model;

        model.Text.Insert(0, "// typed\n");
        await ShellFixture.PumpUntil(() => document.IsModified);
        Assert.True(document.AsksToSave); // the diff is the only view of the file

        // An editor tab on the same file shares the buffer, so closing the diff loses nothing.
        var editor = await f.Shell.OpenFileAsync(file);
        await ShellFixture.PumpUntil(() => editor?.Controller is not null);
        Assert.Same(model, editor!.Model);
        Assert.Equal(2, f.Shell.ViewsOf(model));
        Assert.False(document.AsksToSave); // the tab keeps the edits
        Assert.False(editor.AsksToSave); // and so does the diff

        // Close the tab and the diff is the file's only view again, so it asks after all. The diff is counted from the
        // documents it edits, not from its panes' editors, which it lets go of while its tab isn't the one shown.
        f.Shell.Layout.CloseDocument(editor);
        await ShellFixture.PumpUntil(() => !f.Shell.Editors.Any(e => e.Model == model));
        Assert.Equal(1, f.Shell.ViewsOf(model));
        Assert.True(model.IsModified);
        Assert.True(document.AsksToSave);
    }
}
