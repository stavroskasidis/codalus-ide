using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Codalus.LanguageServices.Protocol;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;

namespace Codalus.Shell.Tests;

/// <summary>Find and Replace (the floating window) and its results in Find Results, on a folder of plain files.</summary>
public class FindInFilesTests
{
    [Fact]
    public void File_types_include_by_name_and_exclude_by_path_below_the_root()
    {
        var root = Path.Combine(Path.GetTempPath(), "solution");
        string In(params string[] parts) => Path.Combine([root, .. parts]);

        var all = new FileTypeFilter(FindInFilesOptions.DefaultFileTypes);
        Assert.True(all.Matches(In("src", "App", "Program.cs"), root));
        Assert.True(all.Matches(In("bin.cs"), root));
        Assert.False(all.Matches(In("src", "App", "bin", "Debug", "App.dll"), root));
        Assert.False(all.Matches(In("obj", "project.assets.json"), root));
        Assert.False(all.Matches(In(".git", "config"), root));
        Assert.True(all.Matches(In(".editorconfig"), root)); // a dot file, not a dot folder

        var csharp = new FileTypeFilter("*.cs; *.razor, !*Generated*");
        Assert.True(csharp.Matches(In("A.cs"), root));
        Assert.True(csharp.Matches(In("Pages", "Index.razor"), root));
        Assert.False(csharp.Matches(In("A.json"), root));
        Assert.False(csharp.Matches(In("A.Generated.cs"), root));
        Assert.True(new FileTypeFilter(string.Empty).Matches(In("anything"), root));

        var options = new FindInFilesOptions("value", MatchCase: true, LookIn: FindScopes.CurrentProject, FileTypes: "*.cs");
        Assert.Equal("Find all \"value\", Match case, Current project, \"*.cs\"", options.Describe("Find all"));

        // A walk of the disk doesn't go into the folders a "!…\*" pattern leaves out whole.
        Assert.True(all.ExcludesFolder(In("src", "App", "bin"), root));
        Assert.True(all.ExcludesFolder(In("obj"), root));
        Assert.True(all.ExcludesFolder(In(".git"), root));
        Assert.False(all.ExcludesFolder(In("src", "App"), root));
        Assert.False(all.ExcludesFolder(In("binaries"), root));
        Assert.False(new FileTypeFilter(@"!*\bin\*.cs").ExcludesFolder(In("bin"), root)); // only some of its files
        Assert.False(new FileTypeFilter(@"*\bin\*").ExcludesFolder(In("bin"), root)); // an including pattern
    }

    [Fact]
    public void Look_in_offers_folder_modes_scopes_and_keeps_the_choice_across_them()
    {
        var current = Path.Combine(Path.GetTempPath(), "ws", "src");
        Assert.Equal(
            [FindScopes.EntireWorkspace, FindScopes.CurrentProject, $"Current directory ({current})", FindScopes.OpenDocuments, FindScopes.CurrentDocument],
            FindScopes.ForFolder(current));
        Assert.Equal([FindScopes.EntireWorkspace, FindScopes.CurrentProject, FindScopes.OpenDocuments, FindScopes.CurrentDocument], FindScopes.ForFolder(null));
        Assert.True(FindScopes.IsCurrentDirectory(FindScopes.CurrentDirectory(current), out var folder));
        Assert.Equal(current, folder);
        Assert.False(FindScopes.IsCurrentDirectory(current, out _));

        // The entire solution and the entire workspace stand for each other; a folder that was browsed to stays.
        Assert.Equal(FindScopes.EntireWorkspace, FindScopes.Equivalent(FindScopes.EntireSolution, FindScopes.ForFolder(current)));
        Assert.Equal(FindScopes.EntireSolution, FindScopes.Equivalent(FindScopes.EntireWorkspace, FindScopes.All));
        Assert.Equal(FindScopes.CurrentDocument, FindScopes.Equivalent(FindScopes.CurrentDocument, FindScopes.ForFolder(null)));
        Assert.Equal(current, FindScopes.Equivalent(current, FindScopes.All));
        var other = FindScopes.CurrentDirectory(Path.Combine(Path.GetTempPath(), "ws", "docs"));
        Assert.Equal(FindScopes.CurrentDirectory(current), FindScopes.Equivalent(other, FindScopes.ForFolder(current)));
        Assert.Equal(FindScopes.EntireWorkspace, FindScopes.Equivalent(other, FindScopes.ForFolder(null)));
        Assert.Equal(FindScopes.EntireSolution, FindScopes.Equivalent(other, FindScopes.All));
    }

    [AvaloniaFact]
    public async Task In_folder_mode_find_in_files_searches_the_folder_with_the_classic_ides_scopes()
    {
        // The maintainer's report: with a folder open (no solution, no project loaded), Find All found nothing (the entire
        // solution was the loaded projects' files), and Look in offered "Entire solution" without one.
        await using var f = ShellFixture.Create();
        var folder = Path.Combine(f.UserData, "ws");
        string In(string relative) => Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
        foreach (var (file, text) in new[]
        {
            ("README.md", "needle in the readme\n"),
            ("src/App/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n"),
            ("src/App/Program.cs", "// needle in the program\n"),
            ("src/App/Models/Person.cs", "class Person { } // needle\n"),
            ("src/App/bin/Debug/App.txt", "needle in bin\n"),
            ("src/Lib/Lib.cs", "// needle in another project's folder\n"),
            (".git/description", "needle in git\n"),
        })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(In(file))!);
            await File.WriteAllTextAsync(In(file), text, TestContext.Current.CancellationToken);
        }

        f.Shell.Trust.Trust(folder);
        await f.Shell.OpenFolderWorkspaceAsync(folder);
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Solution is { IsFolder: true }, seconds: 60);
        var find = f.Shell.FindReplace;
        var results = f.Shell.FindResults;
        async Task<string[]> FindAllAsync(string lookIn)
        {
            f.Shell.FindInFiles();
            find.Query = "needle";
            find.LookIn = lookIn;
            await find.FindAllAsync();
            return [.. results.Rows.Where(r => r.IsHeader).Select(r => r.Path).Order(StringComparer.Ordinal)];
        }

        // No document: the folder's scopes without a current directory, the entire workspace chosen.
        f.Shell.FindInFiles();
        Assert.Equal(FindScopes.ForFolder(null), find.LookInOptions);
        Assert.Equal(FindScopes.EntireWorkspace, find.LookIn);
        string[] everything = [.. new List<string> { "README.md", "src/App/Models/Person.cs", "src/App/Program.cs", "src/Lib/Lib.cs" }.Select(In).Order(StringComparer.Ordinal)];
        Assert.Equal(everything, await FindAllAsync(FindScopes.EntireWorkspace));
        NavigationDepthTests.Screenshot(f, "find-in-folder-results");
        Assert.StartsWith("Find all \"needle\", Entire Workspace", results.Title, StringComparison.Ordinal);
        Assert.Equal(everything, await FindAllAsync(FindScopes.EntireSolution)); // the agents' search, and an older Look in

        // With a document: its folder is the current directory; the current project is the folder of the project file
        // nearest above it, which nobody loaded.
        await f.Shell.OpenFileAsync(In("src/App/Models/Person.cs"));
        f.Shell.FindInFiles();
        var models = FindScopes.CurrentDirectory(In("src/App/Models"));
        Assert.Equal(FindScopes.ForFolder(In("src/App/Models")), find.LookInOptions);
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<FindReplaceView>().Any(v => v.IsEffectivelyVisible));
        var lookIn = f.Window.GetVisualDescendants().OfType<FindReplaceView>().First().GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>()
            .Single(c => Avalonia.Automation.AutomationProperties.GetName(c) == "Look in");
        lookIn.IsDropDownOpen = true;
        NavigationDepthTests.Screenshot(f, "find-in-folder-look-in");
        lookIn.IsDropDownOpen = false;
        ShellFixture.Pump();
        Assert.Equal([In("src/App/Models/Person.cs"), In("src/App/Program.cs")], await FindAllAsync(FindScopes.CurrentProject));
        Assert.Equal([In("src/App/Models/Person.cs")], await FindAllAsync(models));

        // Another document's folder replaces the current directory, kept as the choice; a browsed folder stays listed.
        await f.Shell.OpenFileAsync(In("src/Lib/Lib.cs"));
        find.LookInOptions.Add(In("src"));
        f.Shell.FindInFiles();
        Assert.Equal([.. FindScopes.ForFolder(In("src/Lib")), In("src")], find.LookInOptions);
        Assert.Equal(FindScopes.CurrentDirectory(In("src/Lib")), find.LookIn);
        Assert.Empty(await FindAllAsync(FindScopes.CurrentProject)); // no project file above it
    }

    [AvaloniaFact]
    public async Task Find_and_replace_floats_over_the_documents_and_fills_find_results()
    {
        await using var f = ShellFixture.Create();
        var folder = Directory.CreateTempSubdirectory("codalus-find-").FullName;
        try
        {
            var one = Path.Combine(folder, "a", "One.cs");
            var two = Path.Combine(folder, "a", "Two.txt");
            var four = Path.Combine(folder, "b", "Four.md");
            var ignored = Path.Combine(folder, "bin", "Debug", "Three.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(one)!);
            Directory.CreateDirectory(Path.GetDirectoryName(four)!);
            Directory.CreateDirectory(Path.GetDirectoryName(ignored)!);
            Directory.CreateDirectory(Path.Combine(folder, ".git"));
            await File.WriteAllTextAsync(one, "class One { int value; int Value => value; }\n    // value again\n");
            await File.WriteAllTextAsync(two, "Value\nnothing\n");
            await File.WriteAllTextAsync(four, "A VALUE.\n");
            await File.WriteAllTextAsync(ignored, "value\n");
            await File.WriteAllTextAsync(Path.Combine(folder, ".git", "config"), "value\n");

            // Ctrl+Shift+F shows the window on Find in Files; the Find Results window has no search box of its own.
            var find = f.Shell.FindReplace;
            var results = f.Shell.FindResults;
            await f.RunAsync("workbench.action.findInFiles");
            await ShellFixture.PumpUntil(() => find.IsOpen && f.Window.GetVisualDescendants().OfType<FindReplaceView>().Any(v => v.IsEffectivelyVisible));
            Assert.False(find.IsReplace);

            // An invalid regular expression keeps the window open with the reason.
            find.Query = "(";
            find.UseRegex = true;
            await find.FindAllAsync();
            Assert.True(find.IsOpen);
            Assert.StartsWith("Invalid regular expression", find.Error, StringComparison.Ordinal);
            find.UseRegex = false;

            // Find All: a row per matching line, bin/ and dot folders left out, and the window closes.
            find.Query = "value";
            find.LookIn = folder;
            NavigationDepthTests.Screenshot(f, "find-and-replace");
            await find.FindAllAsync();
            NavigationDepthTests.Screenshot(f, "find-results");
            Assert.False(find.IsOpen);
            Assert.Equal([one, two, four], results.Rows.Where(r => r.IsHeader).Select(r => r.Path));
            var first = results.Rows.First(r => !r.IsHeader);
            Assert.Equal((1, 16, 5), (first.Line, first.Column, first.Length));
            Assert.Equal(15, first.Highlights!.Count); // the line's three matches
            Assert.Equal("// value again", results.Rows[2].Code);
            Assert.Equal([3, 4, 5, 6, 7], results.Rows[2].Highlights); // trimmed text, highlights moved with it
            Assert.Contains("Matching lines: 4", results.Summary, StringComparison.Ordinal);
            Assert.Contains("Matching files: 3", results.Summary, StringComparison.Ordinal);
            Assert.StartsWith("Find all \"value\", " + folder, results.Title, StringComparison.Ordinal);
            Assert.Equal("value", find.QueryHistory[0]);

            // Modify Find shows the window again; Find Next opens each match selected, then Skip File moves on.
            results.ModifyFindCommand.Execute(null);
            Assert.True(find.IsOpen);
            await find.FindNextAsync(backwards: false);
            await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Controller is { } c && c.Model.Path == one && c.Editor.SelectedText == "value");
            Assert.Equal(1, f.Shell.ActiveEditor!.Controller!.Caret.Line);
            await find.SkipFileAsync();
            await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Controller?.Model.Path == two);
            await find.FindNextAsync(backwards: true);
            await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Controller is { } c && c.Model.Path == one && c.Caret.Line == 2);

            // Replace, one match at a time: whole words, case matched; each line's matches in turn.
            await f.RunAsync("workbench.action.replaceInFiles");
            Assert.True(find.IsReplace);
            NavigationDepthTests.Screenshot(f, "replace-in-files");
            find.MatchCase = true;
            find.WholeWord = true;
            find.ReplaceWith = "amount";
            await find.ReplaceAsync(); // a new search: goes to the first match
            await find.ReplaceAsync();
            var editor = f.Shell.ActiveEditor!.Controller!;
            Assert.Equal("class One { int amount; int Value => value; }", editor.Model.Text.GetText(editor.Model.Text.GetLineByNumber(1)));
            Assert.Equal("value", editor.Editor.SelectedText); // the line's next match
            await find.ReplaceAsync();
            await find.ReplaceAsync();
            Assert.Equal("class One { int amount; int Value => amount; }\n    // amount again\n", editor.Model.Text.Text);
            Assert.All(results.Rows.Where(r => !r.IsHeader), r => Assert.True(r.IsReplaced));
            Assert.Contains("int value;", await File.ReadAllTextAsync(one), StringComparison.Ordinal); // open documents stay unsaved

            // Replace All, after a confirmation: open documents in the editor, the others on disk; bin/ untouched.
            find.MatchCase = false;
            find.WholeWord = false;
            find.Query = "value";
            find.ReplaceWith = "Total";
            var replacing = find.ReplaceAllAsync();
            await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
            f.Shell.Dialogs.Accept();
            await replacing;
            Assert.Equal("class One { int amount; int Total => amount; }\n    // amount again\n", editor.Model.Text.Text);
            Assert.Equal("Total\nnothing\n", (await f.Shell.OpenFileAsync(two))!.Model.Text.Text); // opened by Skip File
            Assert.Equal("Value\nnothing\n", await File.ReadAllTextAsync(two));
            Assert.Equal("A Total.\n", await File.ReadAllTextAsync(four));
            Assert.Equal("value\n", await File.ReadAllTextAsync(ignored));
            Assert.StartsWith("Replace all \"value\"", results.Title, StringComparison.Ordinal);
            Assert.Contains("Occurrences replaced: 3", results.Summary, StringComparison.Ordinal);
            await f.Shell.OpenFileAsync(one);
            Assert.Equal("class One { int amount; int Total => amount; }", results.Rows.First(r => r.Path == one && !r.IsHeader).Code);

            // Regular expressions replace with their groups; Current document is the active editor only.
            find.UseRegex = true;
            find.Query = @"(\w+) again";
            find.ReplaceWith = "$1 later";
            find.LookIn = FindScopes.CurrentDocument;
            replacing = find.ReplaceAllAsync();
            await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
            f.Shell.Dialogs.Accept();
            await replacing;
            Assert.EndsWith("// amount later\n", editor.Model.Text.Text, StringComparison.Ordinal);

            // Append results keeps the earlier ones (the same file's under its one header).
            find.UseRegex = false;
            find.Query = "amount";
            await find.FindAllAsync();
            Assert.Equal($"{one} (2)", Assert.Single(results.Rows, r => r.IsHeader).Code);
            find.Query = "class";
            find.AppendResults = true;
            await find.FindAllAsync();
            Assert.Equal($"{one} (3)", Assert.Single(results.Rows, r => r.IsHeader).Code);

            // Escape closes the window.
            f.Shell.FindInFiles();
            await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<FindReplaceView>().Any(v => v.IsEffectivelyVisible));
            find.CloseCommand.Execute(null);
            Assert.False(find.IsOpen);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task A_regular_expression_finds_and_replaces_across_lines_in_either_line_ending()
    {
        // #650: \[Obsolete\]\n found nothing, as each line was matched alone, so the attribute and its line couldn't be removed.
        await using var f = ShellFixture.Create();
        var folder = Directory.CreateTempSubdirectory("codalus-find-").FullName;
        try
        {
            const string Code = "[Obsolete]\npublic class A\n{\n}\n\n[Obsolete]\npublic class B { }\n";
            const string Expected = "public class A\n{\n}\n\npublic class B { }\n";
            var unix = Path.Combine(folder, "Unix.cs");
            var windows = Path.Combine(folder, "Windows.cs");
            await File.WriteAllTextAsync(unix, Code, TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(windows, Code.Replace("\n", "\r\n", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(folder, "Notes.txt"), Code, TestContext.Current.CancellationToken);

            var find = f.Shell.FindReplace;
            var results = f.Shell.FindResults;
            f.Shell.ReplaceInFiles();
            find.Query = @"\[Obsolete\]\n";
            find.UseRegex = true;
            find.LookIn = folder;
            find.FileTypes = "*.cs";
            await find.FindAllAsync();
            Assert.Equal([1, 6], results.Rows.Where(r => !r.IsHeader && r.Path == unix).Select(r => r.Line));
            Assert.Equal([1, 6], results.Rows.Where(r => !r.IsHeader && r.Path == windows).Select(r => r.Line));
            Assert.Equal("[Obsolete]", results.Rows.First(r => !r.IsHeader).Code);

            // Replace, one at a time: the attribute and its line go, and the file's later result moves up with its line.
            var first = results.Rows.First(r => !r.IsHeader).Path;
            find.ReplaceWith = string.Empty;
            await find.ReplaceAsync(); // goes to the first match
            await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Controller is { } c && c.Model.Path == first && c.Editor.SelectedText.Length > 0);
            Assert.Equal(first == windows ? "[Obsolete]\r\n" : "[Obsolete]\n", f.Shell.ActiveEditor!.Controller!.Editor.SelectedText); // the line break selected too
            await find.ReplaceAsync();
            Assert.Equal(5, results.Rows.Single(r => !r.IsHeader && r.Path == first && !r.IsReplaced).Line);
            await find.ReplaceAsync(); // and goes on to the other file
            Assert.Equal(first == windows ? Expected.Replace("\n", "\r\n", StringComparison.Ordinal) : Expected, (await f.Shell.OpenFileAsync(first))!.Model.Text.Text);

            // Replace All: the other file in its editor (Replace opened it), one that isn't open on disk, each keeping its
            // line endings; Notes.txt isn't a *.cs file.
            var closed = Path.Combine(folder, "Closed.cs");
            await File.WriteAllTextAsync(closed, Code.Replace("\n", "\r\n", StringComparison.Ordinal), TestContext.Current.CancellationToken);
            var replacing = find.ReplaceAllAsync();
            await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
            f.Shell.Dialogs.Accept();
            await replacing;
            var other = first == windows ? unix : windows;
            Assert.Equal(other == windows ? Expected.Replace("\n", "\r\n", StringComparison.Ordinal) : Expected, (await f.Shell.OpenFileAsync(other))!.Model.Text.Text);
            Assert.Equal(Expected.Replace("\n", "\r\n", StringComparison.Ordinal), await File.ReadAllTextAsync(closed, TestContext.Current.CancellationToken));
            Assert.Contains("Occurrences replaced: 4", results.Summary, StringComparison.Ordinal);
            Assert.Equal([(1, "public class A"), (5, "public class B { }")], results.Rows.Where(r => !r.IsHeader && r.Path == closed).Select(r => (r.Line, r.Code)));
            Assert.Equal(Code, await File.ReadAllTextAsync(Path.Combine(folder, "Notes.txt"), TestContext.Current.CancellationToken));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task Find_and_replaces_combo_boxes_center_their_text_and_hover_as_one_field()
    {
        // The maintainer's report: Find what's placeholder, Look in's "Entire solution" and File types' patterns sat at
        // the top of their fields, and hovering Find what drew a box around its chevron only.
        await using var f = ShellFixture.Create();
        await f.RunAsync("workbench.action.findInFiles");
        await ShellFixture.PumpUntil(() => f.Shell.FindReplace.IsOpen && f.Window.GetVisualDescendants().OfType<FindReplaceView>().Any(v => v.IsEffectivelyVisible));
        ShellFixture.Pump();
        var view = f.Window.GetVisualDescendants().OfType<FindReplaceView>().First();
        var combos = view.GetVisualDescendants().OfType<Avalonia.Controls.ComboBox>().Where(c => c.IsEffectivelyVisible).ToList();
        Assert.Equal(3, combos.Count); // Find what, Look in, File types
        foreach (var combo in combos)
        {
            var text = ControlSetTests.ShownText(combo);
            var middle = ControlSetTests.TextMiddle(text, combo);
            Assert.True(Math.Abs(middle - (combo.Bounds.Height / 2)) <= 1.5, $"{Avalonia.Automation.AutomationProperties.GetName(combo)}: text centered at {middle:0.#} of {combo.Bounds.Height}");
        }

        // Find what has the focus: the field's 2 px focus edge goes around the text and the chevron, and the text box
        // draws no edge or fill of its own over it.
        var variant = f.Window.ActualThemeVariant;
        (Avalonia.Controls.Border Field, Avalonia.Controls.TextBox Text, Avalonia.Controls.Border Inner) Parts(Avalonia.Controls.ComboBox combo)
        {
            var text = combo.GetVisualDescendants().OfType<Avalonia.Controls.TextBox>().First(t => t.Name == "PART_EditableTextBox");
            return (combo.GetVisualDescendants().OfType<Avalonia.Controls.Border>().First(b => b.Name == "Background"), text,
                text.GetVisualDescendants().OfType<Avalonia.Controls.Border>().First(b => b.Name == "PART_BorderElement"));
        }

        void ExpectOneField(Avalonia.Controls.ComboBox combo, string border, double thickness)
        {
            ShellFixture.Pump();
            var (field, _, inner) = Parts(combo);
            Assert.Equal(ControlSetTests.Token(border, variant), ControlSetTests.BrushColor(field.BorderBrush));
            Assert.Equal(new Avalonia.Thickness(thickness), field.BorderThickness);
            Assert.Equal(combo.Bounds.Width, field.Bounds.Width);
            Assert.True(inner.Background is null || inner.Background is Avalonia.Media.ISolidColorBrush { Color.A: 0 }, $"the text box fills {inner.Background}");
            Assert.Equal(default, inner.BorderThickness);
        }

        Assert.True(Parts(combos[0]).Text.IsFocused);
        ExpectOneField(combos[0], "Shell.Focus", 2);

        // Find in Files and Replace in Files are tabs inside a view (TabStrip.viewTabs): 28 px, the hairline across the
        // window under them, covered by the selected tab's underline.
        var modes = view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>().Single(t => t.Name == "ModeTabs");
        var frame = view.GetVisualDescendants().OfType<Avalonia.Controls.Border>().Single(b => b.Name == "Frame");
        Assert.Contains("viewTabs", modes.Classes);
        Assert.Equal(new Avalonia.Thickness(0, 0, 0, 1), modes.BorderThickness);
        Assert.Equal(ControlSetTests.Token("Shell.ViewTabs.Rule", variant), ControlSetTests.BrushColor(modes.BorderBrush));
        Assert.Equal(frame.Bounds.Width - frame.BorderThickness.Left - frame.BorderThickness.Right, modes.Bounds.Width);
        var mode = (Avalonia.Controls.Control)modes.ContainerFromIndex(modes.SelectedIndex)!;
        Assert.Equal(28, mode.Bounds.Height);
        Assert.Equal(modes.Bounds.Height, ControlSetTests.Underline(mode, modes).Bottom);

        // Look in under the pointer, over its text: the field's border takes the hover color all around.
        var lookIn = combos[1];
        ControlSetTests.SetState(lookIn, ":pointerover");
        ControlSetTests.SetState(Parts(lookIn).Text, ":pointerover");
        ExpectOneField(lookIn, "Shell.Input.Border.Hover", 1);
        ControlSetTests.SetState(lookIn, ":pointerover", false);
        ControlSetTests.SetState(Parts(lookIn).Text, ":pointerover", false);

        // Find what lists what was typed before (ComboBox.history), so its list has no check column; Look in and File
        // types list choices, and the one in each's text has the check beside it, from the window's first opening.
        Assert.Contains("history", combos[0].Classes);
        Assert.DoesNotContain("history", combos[1].Classes);
        Assert.DoesNotContain("history", combos[2].Classes);
        var find = f.Shell.FindReplace;
        find.QueryHistory.Add("Greet");
        find.QueryHistory.Add("Person");
        find.Query = "Greet";
        ShellFixture.Pump();
        var typed = ControlSetTests.OpenRows(combos[0]);
        Assert.True(typed[0].IsSelected);
        Assert.All(typed, r => Assert.False(ControlSetTests.Check(r).IsVisible));
        combos[0].IsDropDownOpen = false;
        ShellFixture.Pump();
        foreach (var (choices, text) in new[] { (lookIn, find.LookIn), (combos[2], find.FileTypes) })
        {
            var rows = ControlSetTests.OpenRows(choices);
            Assert.Equal(text, Assert.Single(rows, r => ControlSetTests.Check(r).IsVisible).Content);
            choices.IsDropDownOpen = false;
            ShellFixture.Pump();
        }
    }

    [AvaloniaFact]
    public async Task Find_results_filter_group_list_and_keep_results_like_the_classic_ide()
    {
        await using var f = ShellFixture.Create();
        var folder = Directory.CreateTempSubdirectory("codalus-find-").FullName;
        try
        {
            var one = Path.Combine(folder, "a", "One.cs");
            var two = Path.Combine(folder, "a", "Two.txt");
            var four = Path.Combine(folder, "b", "Four.md");
            Directory.CreateDirectory(Path.GetDirectoryName(one)!);
            Directory.CreateDirectory(Path.GetDirectoryName(four)!);
            await File.WriteAllTextAsync(one, "class One { int value; }\n    // value again\n");
            await File.WriteAllTextAsync(two, "Value\nnothing\n");
            await File.WriteAllTextAsync(four, "A VALUE.\n");

            var find = f.Shell.FindReplace;
            var results = f.Shell.FindResults;
            find.Query = "value";
            find.LookIn = folder;
            await find.FindAllAsync();
            var page = results.CurrentPage;
            Assert.Equal(1, page.Number);
            Assert.Equal("Find Results 1", page.Header);
            Assert.False(results.HasManyPages);
            Assert.True(results.ModifyFindCommand.CanExecute(null));
            Assert.Equal(FindResultsGrouping.File, page.FilesGroupBy);
            Assert.Equal(7, page.Rows.Count); // three file headers, four matches

            // Search Find Results: matches whose code or file name contain the text, under their files' headers, counted.
            page.Filter = "AGAIN";
            Assert.Equal([$"{one} (1)", "// value again"], page.Rows.Select(r => r.Code));
            Assert.Contains("Shown: 1 of 4", page.Summary, StringComparison.Ordinal);
            page.Filter = "two.txt";
            Assert.Equal([two, two], page.Rows.Select(r => r.Path));
            page.Filter = "zzz";
            Assert.Empty(page.Rows);
            page.Filter = string.Empty;
            Assert.Equal(7, page.Rows.Count);
            Assert.DoesNotContain("Shown:", page.Summary, StringComparison.Ordinal);

            // Group by Path and file: a folder, its files, their matches, as a tree whose headers collapse.
            page.FilesGroupBy = FindResultsGrouping.PathAndFile;
            var a = Path.GetDirectoryName(one)!;
            var b = Path.GetDirectoryName(four)!;
            Assert.Equal(
                [$"{a} (3)", "One.cs (2)", "class One { int value; }", "// value again", "Two.txt (1)", "Value", $"{b} (1)", "Four.md (1)", "A VALUE."],
                page.Rows.Select(r => r.Code));
            Assert.Equal([0, 1, 2, 2, 1, 2, 0, 1, 2], page.Rows.Select(r => r.Depth));
            page.SelectedRow = page.Rows[3];
            page.Toggle(page.Rows[0]);
            Assert.Equal([$"{a} (3)", $"{b} (1)", "Four.md (1)", "A VALUE."], page.Rows.Select(r => r.Code));
            Assert.False(page.Rows[0].IsExpanded);
            Assert.Equal("chevron-right", page.Rows[0].Chevron);
            Assert.Equal(page.Rows[0], page.SelectedRow); // the collapsed header takes the selection
            await page.GoToAsync(1); // Next skips what is collapsed
            Assert.Equal("A VALUE.", page.SelectedRow!.Code);
            Assert.True(page.SetExpanded(page.Rows[0], expanded: true));
            Assert.Equal(9, page.Rows.Count);
            Assert.Equal("A VALUE.", page.SelectedRow!.Code); // the selection stays on its match

            // Group by None: the matches alone; List View: flat with full paths, and Group by doesn't apply.
            page.FilesGroupBy = FindResultsGrouping.None;
            Assert.Equal(4, page.Rows.Count);
            Assert.All(page.Rows, r => Assert.False(r.IsHeader));
            Assert.Equal("One.cs", page.Rows[0].FileName);
            page.IsListView = true;
            Assert.False(page.CanGroupFiles);
            Assert.Equal([one, one, two, four], page.Rows.Select(r => r.FileName));
            page.IsListView = false;
            page.FilesGroupBy = FindResultsGrouping.File;
            Assert.Equal(7, page.Rows.Count);

            // Keep Results: the next Find All opens Find Results 2 and the kept results stay; a later one reuses page 2.
            f.Shell.Layout.ShowToolWindow(FindResultsViewModel.ToolWindowId, focus: false);
            page.KeepResults = true;
            find.Query = "nothing";
            await find.FindAllAsync();
            Assert.True(results.HasManyPages);
            var second = results.CurrentPage;
            Assert.Equal("Find Results 2", second.Header);
            Assert.Equal(2, second.Rows.Count);
            Assert.Equal(7, page.Rows.Count);
            Assert.Same(results.Rows, second.Rows);
            await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<FindResultsView>().Any(v => v.IsEffectivelyVisible
                && v.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.TabStrip>().Any(t => t.IsEffectivelyVisible && t.ItemCount == 2)));
            NavigationDepthTests.Screenshot(f, "find-results-kept");
            find.Query = "class";
            await find.FindAllAsync();
            Assert.Equal(2, results.Pages.Count);
            Assert.Same(second, results.CurrentPage);
            Assert.StartsWith("Find all \"class\"", second.Title, StringComparison.Ordinal);

            // Modify Find on a kept page shows Find and Replace with that page's search.
            results.CurrentPage = page;
            find.Query = "something else";
            results.ModifyFindCommand.Execute(null);
            Assert.True(find.IsOpen);
            Assert.Equal("value", find.Query);
            Assert.Equal(folder, find.LookIn);
            find.Close();

            // Closing a page leaves the others; the last one is cleared instead.
            page.CloseCommand.Execute(null);
            Assert.Equal([second], results.Pages);
            Assert.Same(second, results.CurrentPage);
            Assert.False(results.HasManyPages);
            second.CloseCommand.Execute(null);
            Assert.Single(results.Pages);
            Assert.Empty(second.Rows);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
