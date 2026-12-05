using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Codalus.LanguageServices.Protocol;
using Codalus.Shell.Editor;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Git;

namespace Codalus.Shell.Tests;

/// <summary>
/// The diff document (#86, D45): its sides in the editor's colors, from the real texts; on a git repository made in a
/// temporary folder.
/// </summary>
public sealed class DiffDocumentTests
{
    private static readonly int s_keyword = TokenTypes.IndexOf("keyword");
    private static readonly int s_comment = TokenTypes.IndexOf("comment");

    private const string Original = """
        namespace Greetings;

        public static class Greeter
        {
            // Says hello.
            public static string Greet(string name) => $"Hello from {name}";

            public static string Wave() => "o/";
        }

        """;

    internal static string Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} (exit code {process.ExitCode}, 0x{process.ExitCode:X8}): {error}");
        return output;
    }

    /// <summary>A repository with Greeter.cs committed, open in the shell's Git service (no solution: nothing to build).</summary>
    internal static async Task<(ShellFixture Fixture, string Folder, string File)> RepositoryAsync(string text = Original)
    {
        var f = ShellFixture.Create();
        var folder = Path.Combine(f.UserData, "repo");
        Directory.CreateDirectory(folder);
        Git(folder, "init", "-q", "-b", "main");
        Git(folder, "config", "user.name", "Ada Tester");
        Git(folder, "config", "user.email", "ada@example.com");
        Git(folder, "config", "commit.gpgsign", "false");
        Git(folder, "config", "core.autocrlf", "false");
        var file = Path.Combine(folder, "Greeter.cs");
        await File.WriteAllTextAsync(file, text);
        Git(folder, "add", ".");
        Git(folder, "commit", "-q", "-m", "initial");
        Assert.True(await f.Shell.Git.OpenAsync(folder, CancellationToken.None));
        return (f, folder, file);
    }

    private static int LineOf(string text, string contains) =>
        Array.FindIndex(text.Split('\n'), l => l.Contains(contains, StringComparison.Ordinal)) + 1;

    private static int ColumnOf(string text, int line, string word) =>
        text.Split('\n')[line - 1].IndexOf(word, StringComparison.Ordinal);

    /// <summary>
    /// The token type drawn at a pane's 1-based line and 0-based character, and on a miss what was drawn there: the line's
    /// tokens with their types, and which side the language service's tokens replaced. Once, on Linux (a local
    /// validation, 2026-11-25; docs/ci-flakes.md), the index side's <c>class</c> was drawn as <c>namespace</c> (type 0),
    /// and passed 40 of 40 alone and under load.
    /// </summary>
    private static void AssertType(int expected, DiffView view, DiffViewModel vm, DiffPaneSide side, string paneText, int line, int character)
    {
        var actual = view.ColoredTypeAt(side, line, character);
        if (actual == expected)
        {
            return;
        }

        static string Name(int type) => (uint)type < (uint)TokenTypes.All.Length ? TokenTypes.All[type] : type.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var colors = side == DiffPaneSide.Old ? vm.OldColors : vm.NewColors;
        var text = (uint)(line - 1) < (uint)paneText.Split('\n').Length ? paneText.Split('\n')[line - 1] : "(no such line)";
        var drawn = string.Join(", ", (colors?.Line(line - 1).ToArray() ?? []).Select(t => $"{t.Start}+{t.Length} {Name(t.Type)}"));
        Assert.Fail($"The {side} side's line {line}, character {character}, was drawn as {Name(actual)}, not {Name(expected)}. The line: '{text}'. Its tokens (the file's line {line}, which a side-by-side pane's line is before any filler): {drawn}. The language service's tokens replaced the {(vm.OpenSideIsOld is { } old ? (old ? "old" : "new") : "neither")} side.");
    }

    [Fact]
    public void The_diff_settings_default_to_side_by_side()
    {
        var layout = Assert.Single(BuiltIns.GitSettings(), d => d.Key == BuiltIns.DiffLayoutSetting);
        Assert.Equal(DiffViewModel.LayoutSideBySide, layout.Default.GetString());
        Assert.Equal([DiffViewModel.LayoutSideBySide, DiffViewModel.LayoutInline], layout.Enum);
        Assert.Equal(Workbench.Settings.SettingScope.User, layout.Scope);
    }

    [AvaloniaFact]
    public async Task Both_sides_and_the_inline_view_are_colored_by_the_grammar()
    {
        var (f, _, file) = await RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, Original.Replace("    public static string Wave", "    public static int Count => 3;\n\n    public static string Wave", StringComparison.Ordinal).Replace("// Says hello.", "// Says hello to someone.", StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);

        var document = await f.Shell.OpenDiffAsync(file, staged: false);
        Assert.NotNull(document);
        var vm = document.ViewModel;
        await ShellFixture.PumpUntil(() => vm is { OldColors: not null, NewColors: not null } && f.Window.GetVisualDescendants().OfType<DiffView>().Any());
        var view = f.Window.GetVisualDescendants().OfType<DiffView>().Single();

        // The index side (a git blob) and the working tree, each by the C# grammar: keywords and comments in the editor's colors.
        var left = view.LeftText;
        var right = view.RightText;
        var classLine = LineOf(left, "public static class");
        AssertType(s_keyword, view, vm, DiffPaneSide.Old, left, classLine, ColumnOf(left, classLine, "class"));
        AssertType(s_comment, view, vm, DiffPaneSide.Old, left, LineOf(left, "// Says hello."), 6);
        var added = LineOf(right, "Count => 3");
        AssertType(s_keyword, view, vm, DiffPaneSide.New, right, added, ColumnOf(right, added, "int"));
        AssertType(s_comment, view, vm, DiffPaneSide.New, right, LineOf(right, "to someone"), 6);
        Assert.True(view.LineColors(DiffPaneSide.Old, classLine) >= 2, "the index side's class line is drawn in one color");

        // The working tree's side is the editor's (ADR 0008), so its controller colors it, a frame after it took over.
        await ShellFixture.PumpUntil(() => view.LineColors(DiffPaneSide.New, added) >= 2);
        Assert.True(view.LineColors(DiffPaneSide.New, added) >= 2, "the working tree's added line is drawn in one color");

        // A filler row opposite the added line stays plain.
        Assert.Equal(-1, view.ColoredTypeAt(DiffPaneSide.Old, added, 0));

        // Inline: the added line from the new text. The inline view is the working tree's file too (ADR 0008), so a
        // removed line is no line of its text: it is drawn above the line it came before, in the old file's colors.
        vm.SideBySide = false;
        await ShellFixture.PumpUntil(() => view.InlineText.Contains("to someone", StringComparison.Ordinal));
        var inline = view.InlineText;
        var inlineAdded = LineOf(inline, "Count => 3");
        Assert.Equal(s_keyword, view.ColoredTypeAt(DiffPaneSide.Inline, inlineAdded, ColumnOf(inline, inlineAdded, "int")));
        Assert.DoesNotContain("// Says hello.\n", inline, StringComparison.Ordinal);
        var removedRow = vm.Rows.Select((row, index) => (row, index)).Single(r => r.row.IsChange && r.row.OldLine == LineOf(left, "// Says hello.")).index;
        var drawn = view.AboveRowOf(DiffPaneSide.Inline, removedRow);
        Assert.NotNull(drawn);
        Assert.Equal("    // Says hello.", drawn!.Value.Text);
        Assert.Contains(drawn.Value.Colors, run => run.Start <= 6 && 6 < run.Start + run.Length);
    }

    [AvaloniaFact]
    public async Task Colors_come_from_each_files_own_text_never_from_the_composed_pane()
    {
        await using var f = ShellFixture.Create();

        // The removed lines open a block comment that the old file never closes. The inline view shows them just above
        // the added line; colored from the pane's text, the added line would be part of the comment.
        var vm = new DiffViewModel(
            Path.Combine(f.UserData, "Sample.cs"), "test", "old", () => Task.FromResult("int a;\n/* the rest\nof the file\n"), "new", () => Task.FromResult("int a;\nint b;\n"))
        {
            SideBySide = false,
        };
        var document = new DiffDocument(vm, f.Shell.EditorFont, f.Shell.DiffServices);
        await vm.LoadAsync();
        f.Shell.Layout.OpenDocument(document, focus: true);
        await ShellFixture.PumpUntil(() => vm is { OldColors: not null, NewColors: not null } && f.Window.GetVisualDescendants().OfType<DiffView>().Any());
        var view = f.Window.GetVisualDescendants().OfType<DiffView>().Single();

        var inline = view.InlineText;
        var added = LineOf(inline, "int b;");
        Assert.True(added > LineOf(inline, "of the file"), inline);
        Assert.Equal(s_keyword, view.ColoredTypeAt(DiffPaneSide.Inline, added, 0));
        Assert.Equal(s_comment, view.ColoredTypeAt(DiffPaneSide.Inline, LineOf(inline, "of the file"), 0));
    }

    [AvaloniaFact]
    public async Task The_side_that_is_the_open_document_takes_the_language_services_colors()
    {
        await using var f = ShellFixture.Create();
        var path = Path.Combine(f.UserData, "Sample.cs");
        const string NewText = "class A : IThing { }\n";
        var interfaceType = TokenTypes.IndexOf("interface");

        // The language service's tokens (as the C# host sends them) for the open document's text only.
        var services = new DiffServices(f.Shell)
        {
            LanguageOf = _ => "csharp",
            OpenText = (file, text) => file == path && text == NewText,
            SemanticTokensAsync = (file, text, _) => Task.FromResult(file == path && text == NewText ? new[] { 0, 10, 6, interfaceType, 0 } : null),
        };
        var vm = new DiffViewModel(path, "test", "old", () => Task.FromResult("class A : IThing { int x; }\n"), "new", () => Task.FromResult(NewText)) { Services = services };
        await vm.LoadAsync();
        await ShellFixture.PumpUntil(() => vm.OpenSideIsOld is false);

        Assert.Equal(interfaceType, vm.NewColors!.TypeAt(0, 10)); // IThing, an interface, as the editor colors it
        Assert.Equal(TokenTypes.IndexOf("class"), vm.OldColors!.TypeAt(0, 10)); // the grammar's guess: a type name
    }

    [AvaloniaFact]
    public async Task A_large_open_side_asks_for_the_lines_shown_and_keeps_the_grammars_colors_elsewhere()
    {
        await using var f = ShellFixture.Create();
        var path = Path.Combine(f.UserData, "Large.cs");
        var newText = string.Concat(Enumerable.Range(0, 5_000).Select(i => $"class C{i} : IThing {{ }}\n"));
        var interfaceType = TokenTypes.IndexOf("interface");
        var asked = new List<(int Start, int End)>();

        // The service colors IThing on every line it's asked for (as a range answer: lines are the file's).
        var services = new DiffServices(f.Shell)
        {
            LanguageOf = _ => "csharp",
            OpenText = (file, text) => file == path && text == newText,
            SemanticTokensAsync = (_, _, _) => throw new InvalidOperationException("A large file isn't asked for whole."),
            SemanticTokensInAsync = (file, text, start, end, _) =>
            {
                asked.Add((start, end));
                var data = new List<int>();
                var previous = 0;
                for (var line = start; line < end; line++)
                {
                    data.AddRange([line - previous, $"class C{line} : ".Length, 6, interfaceType, 0]);
                    previous = line;
                }

                return Task.FromResult<int[]?>([.. data]);
            },
        };
        var vm = new DiffViewModel(path, "test", "old", () => Task.FromResult(newText.Replace("C0 ", "D0 ", StringComparison.Ordinal)), "new", () => Task.FromResult(newText)) { Services = services };
        await vm.LoadAsync();
        await ShellFixture.PumpUntil(() => vm.OpenSideIsOld is false && asked.Count > 0);

        Assert.Equal((0, DiffViewModel.WindowMargin * 3), asked[0]);
        Assert.Equal(interfaceType, vm.NewColors!.TypeAt(0, "class C0 : ".Length));
        Assert.NotEqual(interfaceType, vm.NewColors.TypeAt(4_000, "class C4000 : ".Length)); // not asked for: the grammar's

        // Lines shown far below: asked for once, with a margin; shown again, not asked for again.
        await vm.SemanticLinesShownAsync(4_001, 4_030);
        await vm.SemanticLinesShownAsync(4_010, 4_020);
        Assert.Equal([(0, DiffViewModel.WindowMargin * 3), (4_000 - DiffViewModel.WindowMargin, 4_030 + DiffViewModel.WindowMargin)], asked);
        Assert.Equal(interfaceType, vm.NewColors!.TypeAt(4_000, "class C4000 : ".Length));
        Assert.Equal(interfaceType, vm.NewColors.TypeAt(0, "class C0 : ".Length)); // the first window's kept
    }

    [AvaloniaFact]
    public async Task The_merge_editors_panes_are_colored_by_the_grammar()
    {
        await using var f = ShellFixture.Create();
        string Write(string name, string text)
        {
            var path = Path.Combine(f.UserData, name);
            File.WriteAllText(path, text);
            return path;
        }

        var local = Write("LOCAL.cs", "class A\n{\n    int Mine;\n}\n");
        var remote = Write("REMOTE.cs", "class A\n{\n    string Theirs;\n}\n");
        var @base = Write("BASE.cs", "class A\n{\n    bool Base;\n}\n");
        var merged = Write("Merged.cs", "class A\n{\n<<<<<<< LOCAL\n    int Mine;\n=======\n    string Theirs;\n>>>>>>> REMOTE\n}\n");

        _ = f.Shell.MergeFilesAsync(local, remote, @base, merged);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<MergeEditorView>().Any());
        var view = f.Window.GetVisualDescendants().OfType<MergeEditorView>().Single();
        await ShellFixture.PumpUntil(() => view.ColoredTypeAt(MergePane.Current, 1, 0) >= 0 && view.ColoredTypeAt(MergePane.Result, 1, 0) >= 0);

        Assert.Equal(s_keyword, view.ColoredTypeAt(MergePane.Current, 1, 0)); // class
        Assert.Equal(s_keyword, view.ColoredTypeAt(MergePane.Incoming, 3, 4)); // string
        Assert.Equal(s_keyword, view.ColoredTypeAt(MergePane.Result, 1, 0));

        // The result is colored again after an edit.
        view.Result.Document.Insert(0, "// note\n");
        await ShellFixture.PumpUntil(() => view.ColoredTypeAt(MergePane.Result, 1, 4) == s_comment);
        Assert.Equal(s_keyword, view.ColoredTypeAt(MergePane.Result, 2, 0));
    }

    [AvaloniaFact]
    public async Task Changed_lines_their_words_and_the_filler_are_drawn_in_the_themes_diff_colors()
    {
        var (f, _, file) = await RepositoryAsync();
        await using var fixture = f;
        // The Start page opens its column seconds late on a busy runner and moves the diff's panes: between the frame
        // and its pixels' points, the removed line's point landed on white (Linux CI, run 41699509674).
        await f.StartViewShownAsync();
        await File.WriteAllTextAsync(file, Original.Replace("string Greet(", "string Hail(", StringComparison.Ordinal).Replace("    public static string Wave() => \"o/\";\n", string.Empty, StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var document = await f.Shell.OpenDiffAsync(file, staged: false);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any() && document!.ViewModel.NewColors is not null);
        var view = f.Window.GetVisualDescendants().OfType<DiffView>().Single();

        // The changed word of the paired lines, whole: "Greet" and "Hail".
        var left = view.LeftText;
        var right = view.RightText;
        var changed = LineOf(right, "Hail(");
        Assert.Equal(changed, LineOf(left, "Greet("));
        Assert.Equal([(ColumnOf(left, changed, "Greet"), 5)], view.WordsAt(DiffPaneSide.Old, changed));
        Assert.Equal([(ColumnOf(right, changed, "Hail"), 4)], view.WordsAt(DiffPaneSide.New, changed));
        Assert.Empty(view.WordsAt(DiffPaneSide.New, 1));

        // Drawn: the line's fill past its end, the word's fill and border, and the hatching opposite the removed line.
        var variant = f.Window.ActualThemeVariant;
        var editor = view.EditorOf(DiffPaneSide.New).TextArea.TextView;
        var oldEditor = view.EditorOf(DiffPaneSide.Old).TextArea.TextView; // its own width: the panes' text views differ
        var removedRow = LineOf(left, "Wave()");
        Assert.True(removedRow > 0, left);

        // The working tree's side is the file itself (ADR 0008): the removed line is no line of its text, so its
        // hatching is drawn in the band of the row instead.
        Assert.True(view.IsLive(DiffPaneSide.New));
        var gapRow = view.ViewModel.Rows.Select((r, i) => (Row: r, Index: i)).Single(p => p.Row.OldLine == removedRow && p.Row.NewLine is null).Index;
        var gap = view.RowBandOf(DiffPaneSide.New, gapRow);
        Assert.NotNull(gap);

        // The changed line's fill where it has no text, its indentation: the line runs past a narrow pane's edge (with a
        // wider font, or Solution Explorer open), so its right end can be a letter. The removed line is short.
        var indent = editor.GetOrConstructVisualLine(editor.Document.GetLineByNumber(changed)).GetVisualPosition(2, AvaloniaEdit.Rendering.VisualYPosition.LineMiddle).X - editor.HorizontalOffset;

        // A frame once both fills are drawn: a few pumps weren't always enough on CI (the removed line still white).
        Avalonia.Media.Imaging.WriteableBitmap? captured = null;
        bool Drawn()
        {
            captured?.Dispose();
            captured = f.Window.CaptureRenderedFrame()!;
            return Pixel(captured, editor, changed, indent) == Token("Shell.Diff.Added.Line", variant)
                && Pixel(captured, oldEditor, removedRow, oldEditor.Bounds.Width - 4) == Token("Shell.Diff.Removed.Line", variant);
        }

        try
        {
            await ShellFixture.PumpUntil(Drawn, seconds: 10);
        }
        catch (Xunit.Sdk.XunitException)
        {
            // The assertions below say which fill is missing.
        }

        using var frame = captured!;
        Assert.Equal(Token("Shell.Diff.Added.Line", variant), Pixel(frame, editor, changed, indent));
        Assert.Equal(Token("Shell.Diff.Removed.Line", variant), Pixel(frame, oldEditor, removedRow, oldEditor.Bounds.Width - 4));
        var row = Row(frame, editor, changed, 0, editor.Bounds.Width - 1);
        Assert.Contains(Token("Shell.Diff.Added.Word", variant), row);
        Assert.Contains(Token("Shell.Diff.Added.WordBorder", variant), row);
        Assert.Contains(Token("Shell.Diff.Filler", variant), Band(frame, editor, gap!.Value, 0, editor.Bounds.Width - 1));
    }

    [AvaloniaFact]
    public async Task Each_side_numbers_its_own_lines_and_has_its_own_status_bar_and_header()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;

        // The working tree with a byte order mark and CRLF line endings, and a line added.
        var text = Original.Replace("    // Says hello.\n", "    // Says hello.\n    // Twice.\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
        await File.WriteAllBytesAsync(file, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(text)]);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var document = await f.Shell.OpenDiffAsync(file, staged: false);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any());
        var view = f.Window.GetVisualDescendants().OfType<DiffView>().Single();

        Assert.Equal("Greeter.cs (Working Tree)", document!.Title);
        Assert.Equal("compare", document.TabIcon);
        Assert.Equal("Greeter.cs (Index)", view.HeaderOf(DiffPaneSide.Old));
        Assert.Equal("Greeter.cs (Working tree)", view.HeaderOf(DiffPaneSide.New));
        Assert.Equal(["SPC", "LF", "UTF-8"], view.StatusOf(DiffPaneSide.Old).Skip(1));
        Assert.Equal(["SPC", "CRLF", "UTF-8 with BOM"], view.StatusOf(DiffPaneSide.New).Skip(1));

        // The added line has a filler opposite: the old side's numbers skip it, so its next line keeps its own number.
        var added = LineOf(view.RightText, "// Twice.");
        Assert.Equal((0, 0), view.NumbersAt(DiffPaneSide.Old, added));
        Assert.Equal((0, added), view.NumbersAt(DiffPaneSide.New, added));
        Assert.Equal((added, 0), view.NumbersAt(DiffPaneSide.Old, added + 1));
        Assert.Equal((0, added + 1), view.NumbersAt(DiffPaneSide.New, added + 1));

        // The caret's line in each status bar: the file's line, not the pane's.
        view.EditorOf(DiffPaneSide.Old).TextArea.Caret.Line = added + 1;
        view.EditorOf(DiffPaneSide.Old).TextArea.Caret.Column = 3;
        Assert.Equal($"Ln: {added}   Ch: 3", view.StatusOf(DiffPaneSide.Old)[0]);
        Assert.Equal("1 change", view.CountText);
        Assert.Equal(("−0", "+1"), view.LineCounts);

        // Staged: HEAD against the index.
        Git(folder, "add", ".");
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var staged = await f.Shell.OpenDiffAsync(file, staged: true);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any(v => v.ViewModel == staged!.ViewModel));
        var stagedView = f.Window.GetVisualDescendants().OfType<DiffView>().Single(v => v.ViewModel == staged!.ViewModel);
        Assert.Equal("Greeter.cs (Staged)", staged!.Title);
        Assert.Equal("Greeter.cs (HEAD)", stagedView.HeaderOf(DiffPaneSide.Old));
        Assert.Equal("Greeter.cs (Index)", stagedView.HeaderOf(DiffPaneSide.New));

        // A revision comparison's title reads in its direction.
        var revisions = new DiffDocument(new DiffViewModel(file, "k", "3f2a1c9", () => Task.FromResult("a\n"), "8b7e4d2", () => Task.FromResult("b\n")), f.Shell.EditorFont);
        Assert.Equal("Greeter.cs (3f2a1c9 → 8b7e4d2)", revisions.Title);
    }

    [AvaloniaFact]
    public async Task The_layout_is_a_setting_F8_moves_between_changes_and_the_view_keeps_its_place()
    {
        var (f, _, file) = await RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, Original.Replace("namespace Greetings;", "namespace Greetings.Core;", StringComparison.Ordinal).Replace("\"o/\"", "\"\\o/\"", StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var document = await f.Shell.OpenDiffAsync(file, staged: false);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any());
        var view = f.Window.GetVisualDescendants().OfType<DiffView>().Single();
        Assert.True(document!.ViewModel.SideBySide);

        // F8 and Shift+F8 (the commands their keys run while the diff has the focus).
        Assert.Equal(2, document.ViewModel.Changes.Count);
        Assert.Equal("Change 1 of 2", view.CountText); // the first change is shown when the diff opens
        await f.RunAsync("git.diff.nextChange");
        Assert.Equal("Change 2 of 2", view.CountText);
        await f.RunAsync("git.diff.previousChange");
        Assert.Equal("Change 1 of 2", view.CountText);
        Assert.Contains(f.Shell.Workbench.Keybindings.EffectiveRules, r => r.Command == "git.diff.nextChange" && r.When.Text == "focusedView == diff");

        // The splitter: dragged, then double-clicked for half and half.
        document.ViewModel.SplitRatio = 0.3;
        view.ResetSplit();
        Assert.Equal(0.5, document.ViewModel.SplitRatio);

        // Inline from the gear menu: saved in git.diff.layout, so the next diff opens inline.
        document.ViewModel.SideBySide = false;
        await ShellFixture.PumpUntil(() => f.Shell.Workbench.Settings.GetString(BuiltIns.DiffLayoutSetting, "") == DiffViewModel.LayoutInline);
        f.Shell.Layout.CloseDocument(document);
        var again = await f.Shell.OpenDiffAsync(file, staged: false);
        Assert.False(again!.ViewModel.SideBySide);
        await f.RunAsync("git.diff.sideBySide");
        Assert.True(again.ViewModel.SideBySide);
        await ShellFixture.PumpUntil(() => f.Shell.Workbench.Settings.GetString(BuiltIns.DiffLayoutSetting, "") == DiffViewModel.LayoutSideBySide);

        // A tab switch keeps the caret where it was.
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any(v => v.ViewModel == again.ViewModel));
        view = f.Window.GetVisualDescendants().OfType<DiffView>().Single(v => v.ViewModel == again.ViewModel);
        await f.RunAsync("git.diff.nextChange");
        var row = view.CurrentRow;
        await f.Shell.OpenFileAsync(file);
        await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor is not null);
        f.Shell.Layout.OpenDocument(again, focus: true);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any(v => v.ViewModel == again.ViewModel));
        var rebuilt = f.Window.GetVisualDescendants().OfType<DiffView>().Single(v => v.ViewModel == again.ViewModel);
        await ShellFixture.PumpUntil(() => rebuilt.CurrentRow == row);
    }

    [AvaloniaFact]
    public async Task The_navigation_bar_row_is_on_the_open_documents_side_with_an_empty_row_opposite()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, Original.Replace("Hello from", "Hi from", StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);

        // No editor has the file open: the diff holds its document (its language service knows the file, as the classic
        // IDE's right side is the file itself), so the working tree is the open document's side.
        Assert.Null(f.Shell.DiffServices.OpenDocument(file));
        var document = await f.Shell.OpenDiffAsync(file, staged: false);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any() && document!.ViewModel.OpenSideIsOld == false);
        var view = f.Window.GetVisualDescendants().OfType<DiffView>().Single();
        Assert.NotNull(f.Shell.DiffServices.OpenDocument(file));
        Assert.NotNull(document!.ViewModel.Insights);
        await ShellFixture.PumpUntil(() => view.NavigationOf(DiffPaneSide.New).Row && view.NavigationOf(DiffPaneSide.Old).Row);
        Assert.False(view.NavigationOf(DiffPaneSide.Old).Bar); // the empty, disabled row

        // Open in the editor too: the same document, so closing the diff keeps it, and closing the editor then lets it go.
        var editor = await f.Shell.OpenFileAsync(file);
        Assert.Same(f.Shell.DiffServices.OpenDocument(file), editor!.Model);
        f.Shell.Layout.CloseDocument(document);
        Assert.Null(document.ViewModel.Insights);
        Assert.NotNull(f.Shell.DiffServices.OpenDocument(file));
        f.Shell.Layout.CloseDocument(editor);
        await ShellFixture.PumpUntil(() => f.Shell.DiffServices.OpenDocument(file) is null);

        // Closed without an editor: the diff lets go of the document it held.
        var again = await f.Shell.OpenDiffAsync(file, staged: false);
        await ShellFixture.PumpUntil(() => again!.ViewModel.OpenSideIsOld == false);
        f.Shell.Layout.CloseDocument(again!);
        Assert.Null(f.Shell.DiffServices.OpenDocument(file));

        // A staged diff holds nothing: neither side is the working tree.
        Git(folder, "add", ".");
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var staged = await f.Shell.OpenDiffAsync(file, staged: true);
        await ShellFixture.PumpUntil(() => staged!.ViewModel.NewColors is not null);
        Assert.Null(f.Shell.DiffServices.OpenDocument(file));
        Assert.Null(staged!.ViewModel.Insights);
    }

    [AvaloniaFact]
    public async Task Opening_a_diff_scrolls_its_first_change_into_view()
    {
        // The maintainer's report: a diff opened from Git Changes stayed at the top of the file, its first change below.
        var lines = Enumerable.Range(1, 300).Select(i => $"    // line {i}").ToList();
        var text = "namespace Greetings;\n\npublic static class Long\n{\n" + string.Join('\n', lines) + "\n}\n";
        var (f, _, file) = await RepositoryAsync(text);
        await using var fixture = f;
        await File.WriteAllTextAsync(file, text.Replace("// line 240\n", "// line 240, changed\n", StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);

        foreach (var layout in new[] { DiffViewModel.LayoutSideBySide, DiffViewModel.LayoutInline })
        {
            await f.Shell.Workbench.Settings.SetAsync(BuiltIns.DiffLayoutSetting, layout, Workbench.Settings.SettingScope.User, TestContext.Current.CancellationToken);
            var view = await OpenDiffViewAsync(f, file, staged: false);
            var sides = layout == DiffViewModel.LayoutInline ? new[] { DiffPaneSide.Inline } : [DiffPaneSide.Old, DiffPaneSide.New];
            foreach (var side in sides)
            {
                var changed = LineOf(view.EditorOf(side).Text, "// line 240");
                await ShellFixture.PumpUntil(
                    () => view.VisibleLines(side) is var (first, last) && first <= changed && changed <= last,
                    describe: () => $"{layout} {side}: lines {view.VisibleLines(side)} shown, the change on {changed}");
            }

            f.Shell.Layout.CloseDocument(f.Shell.Layout.Documents.OfType<DiffDocument>().Single());
        }
    }

    internal const string TwoChanges = """
        namespace Greetings;

        public static class Greeter
        {
            // Says hi.
            public static string Greet(string name) => $"Hello from {name}";

            public static string Wave() => "\\o/";
        }

        """;

    /// <summary>Clicks a button of the open dialog.</summary>
    private static void Answer(ShellFixture f, string button) => f.Shell.Dialogs.Buttons.Single(b => b.Label == button).Command.Execute(null);

    internal static async Task<DiffView> OpenDiffViewAsync(ShellFixture f, string file, bool staged)
    {
        var document = await f.Shell.OpenDiffAsync(file, staged);
        Assert.NotNull(document);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DiffView>().Any(v => v.ViewModel == document.ViewModel) && document.View is not null);
        return f.Window.GetVisualDescendants().OfType<DiffView>().Single(v => v.ViewModel == document.ViewModel);
    }

    [AvaloniaFact]
    public async Task Stage_Change_stages_the_rows_drawn_even_when_git_puts_two_changes_in_one_hunk()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, TwoChanges);
        Assert.Single(Git(folder, "diff").Split('\n'), l => l.StartsWith("@@", StringComparison.Ordinal)); // one git hunk
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await OpenDiffViewAsync(f, file, staged: false);
        Assert.Equal(2, view.ViewModel.Changes.Count);

        // The second change: F8, then Stage Change (the command the context menu runs).
        await f.RunAsync("git.diff.nextChange");
        Assert.Equal("Change 2 of 2", view.CountText);
        await f.RunAsync("git.diff.stageChange");
        await ShellFixture.PumpUntil(() => !view.ViewModel.IsBusy && view.ViewModel.Changes.Count == 1);
        var staged = Git(folder, "diff", "--cached");
        Assert.Contains("\\o/", staged, StringComparison.Ordinal);
        Assert.DoesNotContain("Says hi", staged, StringComparison.Ordinal);
        Assert.Contains("Says hi", Git(folder, "diff"), StringComparison.Ordinal);

        // The staged diff unstages it: Unstage Change, then nothing is staged.
        var stagedView = await OpenDiffViewAsync(f, file, staged: true);
        Assert.Equal("1 change", stagedView.CountText);
        Assert.Equal(["Unstage Selected Lines", "Unstage Change", "Next Change", "Previous Change", "Copy", "Open Greeter.cs"], stagedView.ContextMenuEntries().Select(e => e.Header));
        Assert.True(await stagedView.ApplyToChangeAsync(DiffAction.Unstage));
        Assert.Equal(string.Empty, Git(folder, "diff", "--cached"));
    }

    [AvaloniaFact]
    public async Task The_working_tree_side_is_the_open_buffer_and_staging_saves_it_first()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;
        var editor = await f.Shell.OpenFileAsync(file);
        await ShellFixture.PumpUntil(() => editor?.Controller is not null);
        editor!.Model.Text.Insert(0, "// unsaved\n");
        Assert.True(editor.Model.IsModified);

        var view = await OpenDiffViewAsync(f, file, staged: false);
        Assert.StartsWith("// unsaved", view.RightText, StringComparison.Ordinal);
        Assert.Equal("Greeter.cs (Working tree) unsaved edits included", view.HeaderOf(DiffPaneSide.New));
        var change = view.ViewModel.Changes[0];
        Assert.Equal("Stage Change: line 1 (saves Greeter.cs first)", view.StagingTooltipOf(change, DiffAction.Stage));

        Assert.True(await view.ApplyToChangeAsync(DiffAction.Stage));
        Assert.False(editor.Model.IsModified);
        Assert.StartsWith("// unsaved", await File.ReadAllTextAsync(file), StringComparison.Ordinal);
        Assert.Contains("+// unsaved", Git(folder, "diff", "--cached"), StringComparison.Ordinal);

        // The diff follows the editor by itself: an edit shows after a pause.
        editor.Model.Text.Insert(0, "// again\n");
        await ShellFixture.PumpUntil(() => view.RightText.StartsWith("// again", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_save_that_changes_the_text_stops_the_action_and_says_so()
    {
        var (repo, _, file) = await RepositoryAsync();
        await using var repoFixture = repo;
        var model = CodeDocument.Create(file, await File.ReadAllTextAsync(file));
        model.Text.Insert(0, "// typed\n");
        string? message = null;
        var services = new DiffServices(repo.Shell)
        {
            OpenDocument = path => path == file ? model : null,
            // Format on save: what is written isn't what was typed.
            SaveAsync = async _ =>
            {
                await File.WriteAllTextAsync(file, "// formatted\n" + Original);
                return true;
            },
            ShowMessage = text => message = text,
        };
        var vm = new DiffViewModel(repo.Shell.Git, file, staged: false) { Services = services };
        await vm.LoadAsync();
        Assert.StartsWith("// typed", vm.NewText, StringComparison.Ordinal);

        Assert.False(await vm.ApplyAsync(DiffAction.Stage, vm.ChangeRows(vm.Changes[0].FirstRow)));
        Assert.Contains("changed as it was saved", message, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Git(Path.GetDirectoryName(file)!, "diff", "--cached"));
    }

    [AvaloniaFact]
    public async Task Discard_asks_first_with_cancel_the_default_and_names_the_lines()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, TwoChanges);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await OpenDiffViewAsync(f, file, staged: false);

        // Discard Change… on the first change (the caret's): asked, cancelled, nothing changed.
        var discarding = view.ApplyToChangeAsync(DiffAction.Discard);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        Assert.Equal("Discard line 5 of Greeter.cs?", f.Shell.Dialogs.Title);
        Assert.Contains("can't be undone", f.Shell.Dialogs.Message, StringComparison.Ordinal);
        Assert.True(f.Shell.Dialogs.Buttons.Single(b => b.Label == "Cancel").IsDefault);
        Assert.Contains(f.Shell.Dialogs.Changes, d => d.IsAdded && d.Text.Contains("Says hi", StringComparison.Ordinal));
        Answer(f, "Cancel");
        Assert.False(await discarding);
        Assert.Equal(TwoChanges, await File.ReadAllTextAsync(file));

        // Again, answered Discard: only that change goes.
        discarding = view.ApplyToChangeAsync(DiffAction.Discard);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        Answer(f, "Discard");
        Assert.True(await discarding);
        var text = await File.ReadAllTextAsync(file);
        Assert.Contains("Says hello.", text, StringComparison.Ordinal);
        Assert.Contains("\\o/", text, StringComparison.Ordinal);

        // Discard All… keeps today's question; Cancel leaves the file.
        var all = view.DiscardAllAsync();
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        Assert.Equal("Discard changes to Greeter.cs?", f.Shell.Dialogs.Title);
        Answer(f, "Cancel");
        Assert.False(await all);
        Assert.Equal(text, await File.ReadAllTextAsync(file));
    }

    [AvaloniaFact]
    public async Task The_staging_column_is_hidden_by_default_and_its_toggle_is_a_setting()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;
        await File.WriteAllTextAsync(file, TwoChanges);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await OpenDiffViewAsync(f, file, staged: false);

        Assert.False(view.ViewModel.ShowStagingControls);
        Assert.Empty(view.StagingButtons);
        Assert.Contains("Stage All", view.ToolbarNames);
        Assert.Contains("Discard All…", view.ToolbarNames);
        Assert.Contains("Show Staging Controls", view.ToolbarNames);
        Assert.Equal(["Stage Selected Lines", "Stage Change", "Discard Selected Lines…", "Discard Change…", "Next Change", "Previous Change", "Copy", "Open Greeter.cs"], view.ContextMenuEntries().Select(e => e.Header));

        // On an unchanged line, the change commands are off.
        view.EditorOf(DiffPaneSide.New).TextArea.Caret.Line = 1;
        view.EditorOf(DiffPaneSide.New).TextArea.Focus();
        Assert.All(view.ContextMenuEntries().Take(4), e => Assert.False(e.Enabled));

        // Shown (the command, as the toolbar's toggle and the gear menu run it): saved, and each change has Stage and Discard.
        await f.RunAsync("git.diff.toggleStagingControls");
        Assert.True(view.ViewModel.ShowStagingControls);
        await ShellFixture.PumpUntil(() => f.Shell.Workbench.Settings.GetBoolean(BuiltIns.DiffStagingControlsSetting, false));
        await ShellFixture.PumpUntil(() => view.StagingButtons.Count == 4);
        Assert.Equal([DiffAction.Stage, DiffAction.Discard, DiffAction.Stage, DiffAction.Discard], view.StagingButtons.Select(b => b.Action));
        Assert.Equal("Stage Change: line 5", view.StagingTooltipOf(view.ViewModel.Changes[0], DiffAction.Stage));

        // Clicking a change's Stage stages that change.
        view.StagingButtons[2].Button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        await ShellFixture.PumpUntil(() => Git(folder, "diff", "--cached").Contains("\\o/", StringComparison.Ordinal) && !view.ViewModel.IsBusy);

        // Stage All, then the staged diff's column has Unstage alone, and Unstage All empties the index.
        Assert.True(await view.StageAllAsync());
        Assert.Equal(string.Empty, Git(folder, "diff"));
        var stagedView = await OpenDiffViewAsync(f, file, staged: true);
        await ShellFixture.PumpUntil(() => stagedView.StagingButtons.Count == 2);
        Assert.All(stagedView.StagingButtons, b => Assert.Equal(DiffAction.Unstage, b.Action));
        Assert.Contains("Unstage All", stagedView.ToolbarNames);
        Assert.True(await stagedView.UnstageAllAsync());
        Assert.Equal(string.Empty, Git(folder, "diff", "--cached"));
    }

    [AvaloniaFact]
    public async Task Summary_folds_the_unchanged_lines_on_both_sides_and_a_click_opens_a_run()
    {
        var text = string.Concat(Enumerable.Range(1, 30).Select(i => $"// line {i}\n"));
        var (f, _, file) = await RepositoryAsync(text);
        await using var fixture = f;
        await File.WriteAllTextAsync(file, text.Replace("// line 15\n", "// LINE 15\n", StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await OpenDiffViewAsync(f, file, staged: false);
        Assert.False(view.ViewModel.IsSummary); // off by default
        Assert.Equal(30, view.LeftText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);

        await f.RunAsync("git.diff.toggleSummary");
        await ShellFixture.PumpUntil(() => view.LeftText.StartsWith('⋯'));
        var left = view.LeftText.Split('\n');
        Assert.Equal("⋯ 11 unchanged lines, 1–11", left[0]);
        Assert.Equal("// line 12", left[1]);
        Assert.Equal("⋯ 12 unchanged lines, 19–30", left[8]);
        Assert.Equal((0, 0), view.NumbersAt(DiffPaneSide.Old, 1));
        Assert.Equal((12, 0), view.NumbersAt(DiffPaneSide.Old, 2));

        // The working tree's side is the file itself (ADR 0008), so it keeps every line and folds the runs away
        // instead of summarizing them: the same runs, the same labels, and as many rows drawn as the index side has.
        Assert.True(view.IsLive(DiffPaneSide.New));
        Assert.Equal(30, view.RightText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(
            [("⋯ 11 unchanged lines, 1–11", 1, 11, true), ("⋯ 12 unchanged lines, 19–30", 19, 30, true)],
            view.FoldsOf(DiffPaneSide.New));
        Assert.Equal(view.DrawnLines(DiffPaneSide.Old), view.DrawnLines(DiffPaneSide.New));

        // F8 still finds the change; a click on the first run opens it.
        await f.RunAsync("git.diff.nextChange");
        Assert.Equal("1 change", view.CountText);
        Assert.Contains("LINE 15", view.EditorOf(DiffPaneSide.New).Document.GetText(view.EditorOf(DiffPaneSide.New).Document.GetLineByNumber(view.EditorOf(DiffPaneSide.New).TextArea.Caret.Line)), StringComparison.Ordinal);
        view.ClickFold(DiffPaneSide.Old, 1);
        await ShellFixture.PumpUntil(() => view.LeftText.StartsWith("// line 1\n", StringComparison.Ordinal));
        Assert.Contains("⋯ 12 unchanged lines", view.LeftText, StringComparison.Ordinal);

        // Opening a run on either side opens it on both: the working tree's side keeps only the second fold too.
        await ShellFixture.PumpUntil(() => view.FoldsOf(DiffPaneSide.New).Count == 1);
        Assert.Equal([("⋯ 12 unchanged lines, 19–30", 19, 30, true)], view.FoldsOf(DiffPaneSide.New));

        // And the other way round: the fold arrow in the working tree's side opens the run on the index side as well.
        view.OpenLiveFold(DiffPaneSide.New, 0);
        await ShellFixture.PumpUntil(() => !view.LeftText.Contains('⋯'));
        Assert.Empty(view.FoldsOf(DiffPaneSide.New));

        await f.RunAsync("git.diff.toggleSummary");
        await ShellFixture.PumpUntil(() => !view.LeftText.Contains('⋯'));
    }

    [AvaloniaFact]
    public async Task No_lines_to_compare_say_why_and_offer_the_next_step()
    {
        var (f, folder, file) = await RepositoryAsync();
        await using var fixture = f;

        // No changes at all (E6).
        var view = await OpenDiffViewAsync(f, file, staged: false);
        await ShellFixture.PumpUntil(() => view.EmptyState is not null);
        Assert.Equal("Greeter.cs has no changes.", view.EmptyState!.Value.Message);
        Assert.Equal("The working tree, the index and HEAD all match.", view.EmptyState.Value.Detail);
        Assert.Equal(["Open File"], view.EmptyState.Value.Actions);
        Assert.Equal("No changes", view.CountText);

        // Only the line endings differ (E5): Stage All stays.
        await File.WriteAllTextAsync(file, Original.Replace("\n", "\r\n", StringComparison.Ordinal));
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        await view.ViewModel.LoadAsync();
        await ShellFixture.PumpUntil(() => view.ViewModel.State == DiffState.OnlyFormat);
        Assert.Equal("Only the line endings differ: LF in the index, CRLF in the working tree.", view.EmptyState!.Value.Message);
        Assert.Equal("Line endings only", view.CountText);
        Assert.True(await view.StageAllAsync());

        // Staged, the working tree matches the index (E1): Open Staged Changes.
        await ShellFixture.PumpUntil(() => view.ViewModel.State == DiffState.NoChanges);
        Assert.Equal("No changes: the working tree matches the index.", view.EmptyState!.Value.Message);
        Assert.Equal(["Open Staged Changes", "Open File"], view.EmptyState.Value.Actions);
        view.ClickEmptyAction("Open Staged Changes");
        await ShellFixture.PumpUntil(() => f.Shell.Layout.Documents.OfType<DiffDocument>().Any(d => d.ViewModel.Staged));

        // A binary file shows each side's size (E2).
        var binary = Path.Combine(folder, "logo.bin");
        await File.WriteAllBytesAsync(binary, [0x89, 0x50, 0x00, 0x01, 0x02]);
        Git(folder, "add", ".");
        Git(folder, "commit", "-q", "-m", "binary");
        await File.WriteAllBytesAsync(binary, [0x89, 0x50, 0x00, 0x01, 0x02, 0x03, 0x04]);
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var binaryView = await OpenDiffViewAsync(f, binary, staged: false);
        await ShellFixture.PumpUntil(() => binaryView.EmptyState is not null);
        Assert.Equal("logo.bin (Index): Binary file, 5 bytes | logo.bin (Working tree): Binary file, 7 bytes", binaryView.EmptyState!.Value.Message);
        Assert.Equal("Binary file", binaryView.CountText);
    }

    [AvaloniaFact]
    public async Task A_file_too_large_waits_for_Compare_Anyway()
    {
        var text = string.Concat(Enumerable.Range(1, DiffViewModel.MaxLines).Select(i => $"{i}\n"));
        var (f, _, file) = await RepositoryAsync(text);
        await using var fixture = f;
        await File.WriteAllTextAsync(file, text + "one more\n");
        await f.Shell.Git.RefreshAsync(TestContext.Current.CancellationToken);
        var view = await OpenDiffViewAsync(f, file, staged: false);
        await ShellFixture.PumpUntil(() => view.EmptyState is not null);
        Assert.Equal(DiffState.TooLarge, view.ViewModel.State);
        Assert.StartsWith("Greeter.cs is too large to compare here (", view.EmptyState!.Value.Message, StringComparison.Ordinal);
        Assert.Contains((DiffViewModel.MaxLines + 1).ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " lines", view.EmptyState.Value.Message, StringComparison.Ordinal);
        Assert.Equal(["Compare Anyway", "Open File"], view.EmptyState.Value.Actions);
        Assert.Equal("Not compared", view.CountText);
        Assert.Empty(view.ViewModel.Rows);

        view.ClickEmptyAction("Compare Anyway");
        await ShellFixture.PumpUntil(() => view.ViewModel is { State: DiffState.Lines, Changes.Count: 1 } && view.EmptyState is null, seconds: 60);
    }

    private static Color Token(string key, Avalonia.Styling.ThemeVariant variant) =>
        Application.Current!.TryGetResource(key, variant, out var value) && value is ISolidColorBrush brush ? brush.Color : throw new InvalidOperationException($"{key} in {variant}");

    /// <summary>The pixel at an x in a text view, in the middle of a 1-based line (just under its top for <paramref name="top"/>).</summary>
    private static Color Pixel(Avalonia.Media.Imaging.WriteableBitmap frame, AvaloniaEdit.Rendering.TextView view, int line, double x, bool top = false)
    {
        var y = view.GetVisualTopByDocumentLine(line) - view.VerticalOffset + (top ? 2 : view.DefaultLineHeight / 2);
        var point = view.TranslatePoint(new Point(x, y), (Visual?)Avalonia.Controls.TopLevel.GetTopLevel(view) ?? view)!.Value;
        using var buffer = frame.Lock();
        var offset = ((int)point.Y * buffer.RowBytes) + ((int)point.X * 4);
        var (b0, b1, b2, b3) = (Marshal.ReadByte(buffer.Address, offset), Marshal.ReadByte(buffer.Address, offset + 1), Marshal.ReadByte(buffer.Address, offset + 2), Marshal.ReadByte(buffer.Address, offset + 3));
        return buffer.Format == PixelFormat.Rgba8888 ? Color.FromArgb(b3, b0, b1, b2) : Color.FromArgb(b3, b2, b1, b0);
    }

    /// <summary>The colors along the rows of pixels of a drawn row's band (a live pane's gap), as <see cref="Row"/>.</summary>
    private static HashSet<Color> Band(Avalonia.Media.Imaging.WriteableBitmap frame, AvaloniaEdit.Rendering.TextView view, (double Top, double Height) band, double from, double to)
    {
        var colors = new HashSet<Color>();
        for (var dy = 1.0; dy < band.Height - 1; dy += 2)
        {
            for (var x = from; x < to; x++)
            {
                var point = view.TranslatePoint(new Point(x, band.Top + dy), (Visual?)Avalonia.Controls.TopLevel.GetTopLevel(view) ?? view)!.Value;
                using var buffer = frame.Lock();
                var offset = ((int)point.Y * buffer.RowBytes) + ((int)point.X * 4);
                var (b0, b1, b2, b3) = (Marshal.ReadByte(buffer.Address, offset), Marshal.ReadByte(buffer.Address, offset + 1), Marshal.ReadByte(buffer.Address, offset + 2), Marshal.ReadByte(buffer.Address, offset + 3));
                colors.Add(buffer.Format == PixelFormat.Rgba8888 ? Color.FromArgb(b3, b0, b1, b2) : Color.FromArgb(b3, b2, b1, b0));
            }
        }

        return colors;
    }

    /// <summary>The colors along a line's rows of pixels, from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static HashSet<Color> Row(Avalonia.Media.Imaging.WriteableBitmap frame, AvaloniaEdit.Rendering.TextView view, int line, double from, double to)
    {
        var colors = new HashSet<Color>();
        for (var dy = 1.0; dy < view.DefaultLineHeight - 1; dy += 2)
        {
            for (var x = from; x < to; x++)
            {
                var y = view.GetVisualTopByDocumentLine(line) - view.VerticalOffset + dy;
                var point = view.TranslatePoint(new Point(x, y), (Visual?)Avalonia.Controls.TopLevel.GetTopLevel(view) ?? view)!.Value;
                using var buffer = frame.Lock();
                var offset = ((int)point.Y * buffer.RowBytes) + ((int)point.X * 4);
                var (b0, b1, b2, b3) = (Marshal.ReadByte(buffer.Address, offset), Marshal.ReadByte(buffer.Address, offset + 1), Marshal.ReadByte(buffer.Address, offset + 2), Marshal.ReadByte(buffer.Address, offset + 3));
                colors.Add(buffer.Format == PixelFormat.Rgba8888 ? Color.FromArgb(b3, b0, b1, b2) : Color.FromArgb(b3, b2, b1, b0));
            }
        }

        return colors;
    }
}
