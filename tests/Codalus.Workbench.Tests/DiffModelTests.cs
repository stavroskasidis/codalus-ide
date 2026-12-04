using Codalus.Workbench.Git;

namespace Codalus.Workbench.Tests;

/// <summary>The diff document's model (#86, D45): rows, the panes' texts and the changed words.</summary>
public sealed class DiffModelTests
{
    private static IReadOnlyList<DiffRow> Rows(string[] oldLines, string[] newLines) => DiffRows.Align(LineDiff.Diff(oldLines, newLines));

    /// <summary>Git Changes opens a file at its first change: an edited, added or removed line, or none.</summary>
    [Fact]
    public void The_first_changed_line_is_an_edit_an_addition_or_the_line_under_a_removal()
    {
        const string Old = "a\nb\nc\nd\n";
        Assert.Equal(3, LineDiff.FirstChangedLine(Old, "a\nb\nC\nd\n"));
        Assert.Equal(2, LineDiff.FirstChangedLine(Old, "a\nx\nb\nc\nd\n"));
        Assert.Equal(2, LineDiff.FirstChangedLine(Old, "a\nc\nd\n"));
        Assert.Equal(4, LineDiff.FirstChangedLine(Old, "a\nb\nc\n"));
        Assert.Equal(1, LineDiff.FirstChangedLine(string.Empty, "new\n"));
        Assert.Null(LineDiff.FirstChangedLine(Old, Old));
        Assert.Null(LineDiff.FirstChangedLine(Old, Old.Replace("\n", "\r\n", StringComparison.Ordinal)));
    }

    [Fact]
    public void Panes_line_up_side_by_side_with_filler_and_inline_shows_each_changes_removed_lines_first()
    {
        string[] old = ["a", "b", "c", "d"];
        string[] now = ["a", "B", "x", "c"];
        var rows = Rows(old, now);
        Assert.Equal(["' '", "'~'", "'+'", "' '", "'-'"], rows.Select(r => $"'{r.Kind}'"));

        var (left, right) = DiffRows.SideBySide(rows, old, now);
        Assert.Equal("a\nb\n\nc\nd\n", left.Text);
        Assert.Equal("a\nB\nx\nc\n\n", right.Text);
        Assert.Equal(" -f -", string.Concat(left.Lines.Select(l => l.Kind)));
        Assert.Equal(" ++ f", string.Concat(right.Lines.Select(l => l.Kind)));
        Assert.Equal((true, 2), left.SourceOf(1));
        Assert.Equal((true, 0), left.SourceOf(2)); // filler
        Assert.Equal((false, 3), right.SourceOf(2));

        // Inline: a change's removed lines, then its added lines (not interleaved row by row).
        var inline = DiffRows.Inline(rows, old, now);
        Assert.Equal("a\nb\nB\nx\nc\nd\n", inline.Text);
        Assert.Equal(" -++ -", string.Concat(inline.Lines.Select(l => l.Kind)));
        Assert.Equal((true, 2), inline.SourceOf(1));
        Assert.Equal((false, 2), inline.SourceOf(2));
        Assert.Equal((false, 4), inline.SourceOf(4)); // an unchanged line shows the new file's line
        Assert.Equal([0, 1, 1, 2, 3, 4], inline.Lines.Select(l => l.Row));
    }

    [Fact]
    public void A_changed_word_is_marked_whole_on_both_lines()
    {
        var (old, now) = WordDiff.Ranges("        services.AddSingleton<IPuzzleSeedReader>(x => x);", "        services.AddScoped<IPuzzleSeedReader>(x => x);");
        Assert.Equal([(17, "AddSingleton".Length)], old);
        Assert.Equal([(17, "AddScoped".Length)], now);

        // Only the word that changed: the extension of "index.html" stays unmarked.
        (old, now) = WordDiff.Ranges("MapFallbackToFile(\"index.html\");", "MapFallbackToFile(\"app.html\");");
        Assert.Equal([(19, 5)], old);
        Assert.Equal([(19, 3)], now);

        // Text added at the end: nothing on the old line, the new words on the new one.
        (old, now) = WordDiff.Ranges("app.UseExceptionHandler(\"/Error\");", "app.UseExceptionHandler(\"/Error\", createScopeForErrors: true);");
        Assert.Empty(old);
        var added = Assert.Single(now);
        Assert.Equal(", createScopeForErrors: true", "app.UseExceptionHandler(\"/Error\", createScopeForErrors: true);".Substring(added.Start, added.Length));

        // Same lines, and lines too long to compare, have none.
        Assert.Equal(([], []), WordDiff.Ranges("same", "same"));
        Assert.Equal(([], []), WordDiff.Ranges(new string('a', WordDiff.MaxLineLength + 1), "b"));
    }

    [Fact]
    public void Changed_tokens_are_marked_whole_on_both_lines_and_a_re_indent_marks_nothing()
    {
        static string Marked(string line, IReadOnlyList<(int Start, int Length)> ranges) => string.Join("|", ranges.Select(r => line.Substring(r.Start, r.Length)));

        // A character diff matches every letter of @SendText in the longer value, so it marks only the new line; whole
        // tokens mark the value on both. The re-indent itself isn't marked.
        const string Old = "        Title=\"@SendText\"";
        const string New = "                Title=\"@Resources.ChatSend\"";
        var (old, now) = WordDiff.TokenRanges(Old, New);
        Assert.Equal(("SendText", "Resources.ChatSend"), (Marked(Old, old), Marked(New, now)));

        // Only indentation differs: nothing.
        (old, now) = WordDiff.TokenRanges("    Icon=\"send\"", "            Icon=\"send\"");
        Assert.Empty(old);
        Assert.Empty(now);

        // Tokens with an unchanged one between them are separate ranges.
        (old, now) = WordDiff.TokenRanges("Icon=\"paper-plane\"", "Icon=\"arrow-up\"");
        Assert.Equal(("paper|plane", "arrow|up"), (Marked("Icon=\"paper-plane\"", old), Marked("Icon=\"arrow-up\"", now)));
    }

    [Fact]
    public void A_change_is_a_run_of_changed_rows_and_each_side_numbers_its_own_lines()
    {
        // Two edits three lines apart: one git hunk at git's three lines of context, two changes here.
        string[] old = ["a", "b", "c", "d", "e", "f", "g"];
        string[] now = ["a", "x", "b", "c", "d", "E", "f", "g"];
        var rows = Rows(old, now);
        var changes = DiffRows.Changes(rows);
        Assert.Equal([new DiffChange(1, 1), new DiffChange(5, 5)], changes);
        Assert.True(changes[1].Contains(5));
        Assert.False(changes[1].Contains(4));

        // The old side's numbers skip its filler line: "b" is line 2 of the old file on the third pane line.
        var (left, right) = DiffRows.SideBySide(rows, old, now);
        Assert.Equal((0, 0), left.NumbersOf(1)); // filler opposite the added "x"
        Assert.Equal((2, 0), left.NumbersOf(2));
        Assert.Equal((0, 3), right.NumbersOf(2));

        // Inline: two columns, the old file's then the new file's.
        var inline = DiffRows.Inline(rows, old, now);
        Assert.Equal((0, 2), inline.NumbersOf(1)); // the added "x"
        Assert.Equal((2, 3), inline.NumbersOf(2)); // "b", unchanged
        Assert.Equal((5, 0), inline.NumbersOf(5)); // the removed "e"
        Assert.Equal((0, 6), inline.NumbersOf(6)); // the added "E"
    }

    [Fact]
    public void Summary_folds_unchanged_runs_to_three_lines_of_context_on_both_sides()
    {
        var old = Enumerable.Range(1, 30).Select(i => $"line {i}").ToArray();
        var now = old.Select(l => l == "line 15" ? "LINE 15" : l).ToArray();
        var rows = Rows(old, now);

        // Lines 1–11 and 19–30 fold; 12–14 and 16–18 stay as context around the change.
        var folds = DiffRows.Folds(rows);
        Assert.Equal([new DiffFold(0, 10), new DiffFold(18, 29)], folds);

        // A run that would hide fewer than four lines stays open.
        Assert.Empty(DiffRows.Folds(Rows(old[..10], [.. old[..5], "x", .. old[6..10]])));
        Assert.Empty(DiffRows.Folds(Rows(old, old)));

        var (left, right) = DiffRows.SideBySide(rows, old, now, folds, (fold, isOld) => $"{fold.Count} unchanged lines, {(isOld ? "old" : "new")}");
        Assert.Equal(left.Lines.Count, right.Lines.Count); // in step
        Assert.Equal('z', left.Lines[0].Kind);
        Assert.Equal("11 unchanged lines, old", left.Text.Split('\n')[0]);
        Assert.Equal("11 unchanged lines, new", right.Text.Split('\n')[0]);
        Assert.Equal((0, 0), left.NumbersOf(0));
        Assert.Equal((true, 0), left.SourceOf(0));
        Assert.Equal((12, 0), left.NumbersOf(1));
        Assert.Equal(1 + 3 + 1 + 3 + 1, left.Lines.Count);

        var inline = DiffRows.Inline(rows, old, now, folds, (fold, _) => $"{fold.Count} unchanged lines");
        Assert.Equal("z   -+   z", string.Concat(inline.Lines.Select(l => l.Kind)));
    }

    /// <summary>
    /// The live pane (the side the editor owns) draws the same rows as the composed one: its own lines, with the other
    /// side's rows above the line they come before, so the two sides stay row for row aligned.
    /// </summary>
    [Fact]
    public void A_live_pane_draws_the_rows_its_composed_pane_does()
    {
        string[] old = ["a", "b", "c", "d"];
        string[] now = ["a", "B", "x", "c"];
        var rows = Rows(old, now);

        var (_, composed) = DiffRows.SideBySide(rows, old, now);
        var live = DiffRows.Live(DiffPaneSide.New, rows, now.Length);
        Assert.Equal(Drawn(composed, now), Drawn(live, now));
        Assert.Equal([now.Length + 1], live.Above.Keys); // the gap opposite "d" goes above no line: the file ends first
        Assert.Empty(live.AboveLine(1));
        Assert.Single(live.AfterEnd);
        Assert.Equal('f', live.AfterEnd[0].Kind);
        Assert.Equal(0, live.RowOf(1));
        Assert.Equal(-1, live.RowOf(now.Length + 1)); // past the end

        // The old file as the live side (a revision compared against the working tree, which is on the left).
        var (left, _) = DiffRows.SideBySide(rows, old, now);
        Assert.Equal(Drawn(left, old), Drawn(DiffRows.Live(DiffPaneSide.Old, rows, old.Length), old));

        // Inline: the removed lines of each change together, above its first line, as the composed pane has them.
        var inline = DiffRows.Live(DiffPaneSide.Inline, rows, now.Length, old);
        Assert.Equal(Drawn(DiffRows.Inline(rows, old, now), now), Drawn(inline, now));
        Assert.Equal("b", inline.AboveLine(2)[0].Text);
    }

    [Fact]
    public void A_live_pane_folds_the_runs_summary_folds()
    {
        var old = Enumerable.Range(1, 30).Select(i => $"line {i}").ToArray();
        var now = old.Select(l => l == "line 15" ? "LINE 15" : l).ToArray();
        var rows = Rows(old, now);
        var folds = DiffRows.Folds(rows);
        string Label(DiffFold fold, bool isOld) => $"{fold.Count} unchanged lines";

        var (_, composed) = DiffRows.SideBySide(rows, old, now, folds, Label);
        var live = DiffRows.Live(DiffPaneSide.New, rows, now.Length, old, folds, Label);
        Assert.Equal(Drawn(composed, now), Drawn(live, now));
        Assert.Equal([new DiffLiveFold(0, 1, 11, "11 unchanged lines"), new DiffLiveFold(18, 19, 30, "12 unchanged lines")], live.Folds);
    }

    /// <summary>What a composed pane draws, row by row: each row's kind and text.</summary>
    private static List<(char Kind, string Text)> Drawn(DiffPane pane, string[] lines)
    {
        var text = pane.Text.Split('\n');
        return [.. pane.Lines.Select((line, i) => (line.Kind, text[i]))];
    }

    /// <summary>What a live pane draws: the rows above each line, the line itself, and one row for each folded run.</summary>
    private static List<(char Kind, string Text)> Drawn(DiffLivePane pane, string[] lines)
    {
        var drawn = new List<(char, string)>();
        for (var line = 1; line <= pane.Lines.Count; line++)
        {
            drawn.AddRange(pane.AboveLine(line).Select(a => (a.Kind, a.Text)));
            if (pane.Folds.FirstOrDefault(f => f.FirstLine == line) is { Label: not null } fold && fold.FirstLine == line)
            {
                drawn.Add(('z', fold.Label));
                line = fold.LastLine;
                continue;
            }

            drawn.Add((pane.Lines[line - 1].Kind, lines[line - 1]));
        }

        drawn.AddRange(pane.AfterEnd.Select(a => (a.Kind, a.Text)));
        return drawn;
    }
}
