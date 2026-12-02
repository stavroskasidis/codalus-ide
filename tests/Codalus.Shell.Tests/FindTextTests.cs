using Codalus.LanguageServices.Protocol;
using Codalus.Shell.ViewModels;

namespace Codalus.Shell.Tests;

/// <summary>Find in Files matches a file's whole text (#650): a regular expression spans lines, whatever the line endings.</summary>
public sealed class FindTextTests
{
    private static List<FindResultRow> Rows(string text, string query, bool regex = true, bool wholeWord = false)
    {
        var rows = new List<FindResultRow>();
        FindText.Of(text).Rows("f.cs", new FindInFilesOptions(query, WholeWord: wholeWord, UseRegex: regex).CreateRegex(), row =>
        {
            rows.Add(row);
            return true;
        });
        return rows;
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void A_line_break_in_the_pattern_finds_the_line_break_of_either_ending(string newline)
    {
        // The issue's attribute and the line it ends.
        var text = $"using System;{newline}[Obsolete]{newline}public class TestClass{newline}{{{newline}}}{newline}";
        foreach (var query in new[] { @"\[Obsolete\]\n", @"\[Obsolete\]\r?\n", @"\[Obsolete\]\r\n", @"\[Obsolete\]\s+public" })
        {
            var row = Assert.Single(Rows(text, query));
            Assert.Equal((2, 0), (row.Line, row.Column));
            Assert.Equal("[Obsolete]", row.Text); // the line it starts on
            Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 9], row.Highlights); // up to the line's end
        }

        // The length is the file's own, line break included, so opening the result selects all of it.
        Assert.Equal(10 + newline.Length, Rows(text, @"\[Obsolete\]\n")[0].Length);
    }

    [Fact]
    public void Line_anchors_and_dots_stop_at_a_windows_line_break_as_they_did_line_by_line()
    {
        const string text = "int a;\r\nint b;\r\n";
        Assert.Equal([1, 2], Rows(text, ";$").Select(r => r.Line));
        Assert.Equal([1, 2], Rows(text, "^int").Select(r => r.Line));
        Assert.All(Rows(text, "int.*"), r => Assert.Equal(6, r.Length)); // no \r in the match
        Assert.Equal("\n", FindText.Of(text).Text[6..7]);
    }

    [Fact]
    public void A_row_per_line_a_match_starts_on_with_every_match_on_it_highlighted_in_the_trimmed_text()
    {
        var rows = Rows("class A { int count; int Count => count; }\n    return Count;\nnone\n", "count");
        Assert.Equal([1, 2], rows.Select(r => r.Line));
        Assert.Equal((14, 5), (rows[0].Column, rows[0].Length));
        Assert.Equal(15, rows[0].Highlights!.Count); // its three matches

        var words = Rows("x\n    return Count;", "Count", regex: false, wholeWord: true);
        var row = Assert.Single(words);
        Assert.Equal(11, row.Column); // in the untrimmed line
        Assert.Equal("return Count;", row.Text);
        Assert.Equal([7, 8, 9, 10, 11], row.Highlights);
        Assert.Empty(Rows("int counter;\nCounts", "Count", regex: false, wholeWord: true));
        Assert.Empty(Rows("abc", "x*")); // empty matches find nothing
    }

    [Fact]
    public void Only_a_carriage_return_outside_a_class_is_made_optional()
    {
        Assert.Equal(@"a(?:\r?)\n", FindText.Pattern(@"a\r\n"));
        Assert.Equal(@"[\r\n]+(?:\r?)", FindText.Pattern(@"[\r\n]+\r"));
        Assert.Equal(@"[]\r](?:\r?)", FindText.Pattern(@"[]\r]\r"));
        Assert.Equal(@"\\r", FindText.Pattern(@"\\r"));
        Assert.Equal("plain", FindText.Pattern("plain"));
    }

    [Fact]
    public void Positions_and_offsets_are_the_files_own()
    {
        var text = FindText.Of("ab\r\ncd\r\r\nef");
        Assert.True(text.HasCrLf);
        Assert.Equal("ab\ncd\nef", text.Text);
        Assert.Equal(new Position(2, 1), text.PositionOf(7));
        Assert.Equal(10, text.OriginalOffset(7));
        Assert.Equal(2, text.OriginalOffset(2)); // a line's end: before its \r
        Assert.Equal("cd", text.LineText(1));
        Assert.Equal("x\r\ny", text.ForFile("x\ny"));

        var unix = FindText.Of("ab\ncd");
        Assert.False(unix.HasCrLf);
        Assert.Equal("x\ny", unix.ForFile("x\ny"));
        Assert.Equal(4, unix.OriginalOffset(4));
    }
}
