using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Codalus.Shell.Editor;
using Codalus.Shell.ViewModels;

namespace Codalus.Shell.Tests;

/// <summary>
/// The editor's find box, laid out as the classic IDE's: a framed panel, options shared with Find and Replace, the
/// selection's and wider scopes, Preserve case, and line breaks in either line ending.
/// </summary>
public sealed class FindBoxTests
{
    private static async Task<CodeEditorController> OpenAsync(ShellFixture f, string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        await f.Shell.OpenFileAsync(path, preview: false, null);
        await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Model.Path == path && f.Shell.ActiveEditor.Controller is not null);
        return f.Shell.ActiveEditor!.Controller!;
    }

    private static async Task SearchedAsync(FindWidget find) =>
        await ShellFixture.PumpUntil(() => !find.IsSearching && find.Status.Length > 0, seconds: 30);

    [AvaloniaFact]
    public async Task The_find_box_is_a_framed_panel_with_the_classic_ides_rows()
    {
        // The maintainer's report: the box drew its controls over the code without a panel (Border.overlay's style didn't
        // reach the Border subclass), unlike the classic IDE's framed box.
        await using var f = ShellFixture.Create();
        f.Window.Width = 1200;
        f.Window.Height = 700;
        var editor = await OpenAsync(f, Path.Combine(f.UserData, "Look.cs"), "class Look\n{\n    int value;\n}\n");
        await f.RunAsync("editor.action.replace");
        var find = editor.Search;
        await ShellFixture.PumpUntil(() => find.IsOpen && find.IsEffectivelyVisible && find.Bounds.Height > 0);
        find.SearchPattern = "value";
        await SearchedAsync(find);

        Assert.IsAssignableFrom<ISolidColorBrush>(find.Background);
        Assert.IsAssignableFrom<ISolidColorBrush>(find.BorderBrush);
        Assert.True(find.BorderThickness.Top > 0 && find.BorderThickness.Left > 0);
        Assert.Equal(FindOptionsState.DefaultBoxWidth, find.Bounds.Width);

        // Find row, replace row (Preserve case with it), options row: the toggles and where to look.
        var tips = find.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).Select(c => ToolTip.GetTip(c) as string).OfType<string>().ToList();
        Assert.Contains("Clear", tips);
        Assert.Contains("Recent searches", tips);
        Assert.Contains("Recent replacements", tips);
        Assert.Contains("Find Next or Previous", tips);
        Assert.Contains("Preserve case", tips);
        Assert.Contains("Look in", tips);
        Assert.Contains("Drag to resize", tips);
        Assert.Equal([FindScopes.Selection, FindScopes.CurrentDocument, FindScopes.OpenDocuments, FindScopes.CurrentProject, FindScopes.EntireSolution], find.Scopes);
        Assert.Equal(FindScopes.CurrentDocument, find.Scope);
        Assert.Equal("1 of 1", find.Status); // typed into the box: its match selected
        NavigationDepthTests.Screenshot(f, "find-box");

        find.IsReplaceMode = false;
        Assert.DoesNotContain("Preserve case", find.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).Select(c => ToolTip.GetTip(c) as string));
    }

    [AvaloniaFact]
    public async Task The_box_shares_its_search_options_and_history_with_find_and_replace_and_keeps_them()
    {
        await using var f = ShellFixture.Create();
        var one = await OpenAsync(f, Path.Combine(f.UserData, "One.cs"), "Value value VALUE\n");
        var find = one.Search;
        find.Open();
        find.SearchPattern = "value";
        find.MatchCase = true;
        find.UseRegex = true;
        var window = f.Shell.FindReplace;
        Assert.Equal("value", window.Query);
        Assert.True(window.MatchCase);
        Assert.True(window.UseRegex);

        // The window's changes reach every box, open or not.
        window.WholeWord = true;
        window.Query = "VALUE";
        Assert.True(find.WholeWords);
        Assert.Equal("VALUE", find.SearchPattern);
        var two = await OpenAsync(f, Path.Combine(f.UserData, "Two.cs"), "VALUE\n");
        Assert.Equal("VALUE", two.Search.SearchPattern);
        Assert.True(two.Search.MatchCase);

        // The history and the options are kept across restarts.
        FindOptionsState.Remember(f.Shell.FindState.QueryHistory, "value");
        FindOptionsState.Remember(f.Shell.FindState.ReplaceHistory, "amount");
        f.Shell.FindState.BoxWidth = 520;
        var snapshot = f.Shell.FindState.Capture();
        var restored = new FindOptionsState();
        restored.Restore(snapshot);
        Assert.Equal(["value"], restored.QueryHistory);
        Assert.Equal(["amount"], restored.ReplaceHistory);
        Assert.True(restored.MatchCase && restored.WholeWord && restored.UseRegex);
        Assert.Equal(520, restored.BoxWidth);
        Assert.Equal(520, find.Width);
    }

    [AvaloniaFact]
    public async Task Replace_uses_groups_preserves_case_and_finds_line_breaks_in_windows_files()
    {
        await using var f = ShellFixture.Create();
        const string Text = "[Obsolete]\r\nclass Value { int value; int VALUE; }\r\n";
        var editor = await OpenAsync(f, Path.Combine(f.UserData, "Crlf.cs"), Text);
        var find = editor.Search;
        find.Open();
        find.IsReplaceMode = true;

        // #650 in the box: \n (and $) at a Windows line break.
        find.UseRegex = true;
        find.SearchPattern = @"\[Obsolete\]\n";
        await SearchedAsync(find);
        Assert.Equal(1, find.MatchCount);
        find.SearchPattern = @"\}$";
        await SearchedAsync(find);
        Assert.Equal(1, find.MatchCount);
        find.SearchPattern = @"\[Obsolete\]\n";
        await SearchedAsync(find);
        find.ReplacePattern = string.Empty;
        await find.ReplaceAllAsync();
        Assert.Equal("class Value { int value; int VALUE; }\r\n", editor.Model.Text.Text);

        // Preserve case, and a regular expression's groups.
        find.UseRegex = false;
        find.PreserveCase = true;
        find.SearchPattern = "value";
        find.ReplacePattern = "amount";
        await SearchedAsync(find);
        await find.ReplaceAllAsync();
        Assert.Equal("class Amount { int amount; int AMOUNT; }\r\n", editor.Model.Text.Text);
        find.PreserveCase = false;
        find.UseRegex = true;
        find.SearchPattern = @"int (\w+);";
        find.ReplacePattern = "long $1;";
        await SearchedAsync(find);
        editor.Editor.CaretOffset = 0;
        find.ReplaceNext(); // selects the first
        find.ReplaceNext(); // replaces it
        Assert.Equal("class Amount { long amount; int AMOUNT; }\r\n", editor.Model.Text.Text);
    }

    [AvaloniaFact]
    public async Task Lines_selected_are_where_find_looks()
    {
        await using var f = ShellFixture.Create();
        var editor = await OpenAsync(f, Path.Combine(f.UserData, "Scope.cs"), "x = 1;\nx = 2;\nx = 3;\nx = 4;\n");
        var document = editor.Model.Text;
        editor.Editor.Select(document.GetLineByNumber(2).Offset, document.GetLineByNumber(3).EndOffset - document.GetLineByNumber(2).Offset);
        await f.RunAsync("editor.action.replace");
        var find = editor.Search;
        Assert.Equal(FindScopes.Selection, find.Scope);
        find.SearchPattern = "x";
        await SearchedAsync(find);
        Assert.Equal(2, find.MatchCount);
        find.ReplacePattern = "y";
        await find.ReplaceAllAsync();
        Assert.Equal("x = 1;\ny = 2;\ny = 3;\nx = 4;\n", document.Text);

        // Opened again without lines selected: the current document again.
        editor.Editor.TextArea.ClearSelection();
        await f.RunAsync("editor.action.find");
        Assert.Equal(FindScopes.CurrentDocument, find.Scope);
        find.SearchPattern = "x";
        await SearchedAsync(find);
        Assert.Equal(2, find.MatchCount);
    }

    [AvaloniaFact]
    public async Task A_wider_scope_goes_on_to_the_next_file_with_a_match_and_replaces_in_all_of_them()
    {
        await using var f = ShellFixture.Create();
        var folder = Path.Combine(f.UserData, "ws");
        var a = Path.Combine(folder, "A.cs");
        var b = Path.Combine(folder, "B.cs");
        var c = Path.Combine(folder, "C.cs");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(b, "// nothing here\n", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(c, "int needle = 3;\n", TestContext.Current.CancellationToken);
        f.Shell.Trust.Trust(folder);
        await f.Shell.OpenFolderWorkspaceAsync(folder);
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Solution is { IsFolder: true }, seconds: 60);
        var editor = await OpenAsync(f, a, "int needle = 1;\n");

        var find = editor.Search;
        find.Open();
        Assert.Contains(FindScopes.EntireWorkspace, find.Scopes);
        find.Scope = FindScopes.EntireWorkspace;
        find.SearchPattern = "needle";
        await SearchedAsync(find);
        editor.Editor.CaretOffset = 0;
        find.FindNext();
        Assert.Equal("needle", editor.Editor.SelectedText);

        // Past A's only match: on to C (B has none), opened with the match selected and its box open.
        find.FindNext();
        await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Model.Path == c && f.Shell.ActiveEditor.Controller is { } next && next.Editor.SelectedText == "needle");
        var other = f.Shell.ActiveEditor!.Controller!;
        Assert.True(other.Search.IsOpen);
        Assert.Equal(FindScopes.EntireWorkspace, other.Search.Scope);

        // And around to A again.
        other.Search.FindNext();
        await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Model.Path == a);

        // Replace All in the scope: Find and Replace's, after its confirmation.
        find.IsReplaceMode = true;
        find.ReplacePattern = "pin";
        var replacing = find.ReplaceAllAsync();
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        f.Shell.Dialogs.Accept();
        await replacing;
        Assert.Equal("int pin = 1;\n", editor.Model.Text.Text);
        Assert.Equal("int pin = 3;\n", (await f.Shell.OpenFileAsync(c))!.Model.Text.Text);
        Assert.Equal("// nothing here\n", await File.ReadAllTextAsync(b, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Preserve_case_follows_capitals_small_letters_and_a_capital_first()
    {
        Assert.Equal("AMOUNT", CasePreserving.Apply("VALUE", "amount"));
        Assert.Equal("amount", CasePreserving.Apply("value", "Amount"));
        Assert.Equal("Amount", CasePreserving.Apply("Value", "amount"));
        Assert.Equal("amountTotal", CasePreserving.Apply("valueX", "amountTotal")); // mixed: as it is
        Assert.Equal("x", CasePreserving.Apply("42", "x"));
    }
}
