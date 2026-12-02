using System.Text;
using System.Text.RegularExpressions;
using Codalus.LanguageServices.Protocol;

namespace Codalus.Shell.ViewModels;

/// <summary>
/// A file's text as Find in Files matches it (#650): the whole text at once, so a regular expression finds what spans
/// lines (<c>\[Obsolete\]\n</c>, <c>\s+</c> across a line break), with each line break as <c>\n</c> (the <c>\r</c>s
/// before it dropped). <c>\n</c>, <c>\r?\n</c> and <c>\r\n</c> then match a line break whatever the file's line endings,
/// and <c>$</c> and <c>.</c> stop before it, as when each line was matched alone. Lines and columns are the file's own;
/// <see cref="OriginalOffset"/> gives an offset in the file's text.
/// </summary>
internal sealed class FindText
{
    private readonly string _original;
    private List<int>? _starts;
    private List<int>? _originalStarts;

    private FindText(string original, string text)
    {
        _original = original;
        Text = text;
    }

    /// <summary>The text that is matched: the file's, with each run of <c>\r</c> before a <c>\n</c> dropped.</summary>
    public string Text { get; }

    /// <summary>Whether the file has <c>\r\n</c> line breaks: a replacement's line breaks become <c>\r\n</c> in it.</summary>
    public bool HasCrLf => !ReferenceEquals(Text, _original);

    public static FindText Of(string text)
    {
        if (!text.Contains("\r\n", StringComparison.Ordinal))
        {
            return new FindText(text, text);
        }

        var builder = new StringBuilder(text.Length);
        var start = 0;
        for (var newline = text.IndexOf('\n'); newline >= 0; newline = text.IndexOf('\n', start))
        {
            var end = newline;
            while (end > start && text[end - 1] == '\r')
            {
                end--;
            }

            builder.Append(text, start, end - start).Append('\n');
            start = newline + 1;
        }

        builder.Append(text, start, text.Length - start);
        return new FindText(text, builder.ToString());
    }

    /// <summary>
    /// A pattern for <see cref="Text"/>: a <c>\r</c> outside a character class may be absent (<c>(?:\r?)</c>), as the
    /// <c>\r</c> of a <c>\r\n</c> is, so <c>\r\n</c> still finds a Windows line break.
    /// </summary>
    public static string Pattern(string pattern)
    {
        if (!pattern.Contains(@"\r", StringComparison.Ordinal))
        {
            return pattern;
        }

        var builder = new StringBuilder(pattern.Length + 8);
        var inClass = false;
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length)
            {
                var next = pattern[++i];
                if (next == 'r' && !inClass)
                {
                    builder.Append(@"(?:\r?)");
                }
                else
                {
                    builder.Append(c).Append(next);
                }

                continue;
            }

            if (c == '[' && !inClass)
            {
                inClass = true;
                builder.Append(c);
                if (i + 1 < pattern.Length && pattern[i + 1] == '^')
                {
                    builder.Append(pattern[++i]);
                }

                if (i + 1 < pattern.Length && pattern[i + 1] == ']')
                {
                    builder.Append(pattern[++i]); // a leading ] is one of the class's characters
                }

                continue;
            }

            if (c == ']')
            {
                inClass = false;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>A replacement for the file: its line breaks as the file has them.</summary>
    public string ForFile(string replacement) =>
        HasCrLf && replacement.Contains('\n', StringComparison.Ordinal)
            ? replacement.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal)
            : replacement;

    public int LineCount => Starts.Count;

    /// <summary>The zero-based line of an offset in <see cref="Text"/>.</summary>
    public int LineOf(int offset)
    {
        var index = Starts.BinarySearch(offset);
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>Where a line starts in <see cref="Text"/>.</summary>
    public int LineStart(int line) => Starts[line];

    /// <summary>A line's length, without its line break.</summary>
    public int LineLength(int line) => (line + 1 < Starts.Count ? Starts[line + 1] - 1 : Text.Length) - Starts[line];

    public string LineText(int line) => Text.Substring(Starts[line], LineLength(line));

    /// <summary>An offset in <see cref="Text"/> as a line and column (the file's own).</summary>
    public Position PositionOf(int offset)
    {
        var line = LineOf(offset);
        return new Position(line, offset - Starts[line]);
    }

    /// <summary>The offset in the file's text of an offset in <see cref="Text"/>.</summary>
    public int OriginalOffset(int offset)
    {
        if (!HasCrLf)
        {
            return offset;
        }

        var line = LineOf(offset);
        return OriginalStarts[line] + offset - Starts[line];
    }

    /// <summary>The offset in <see cref="Text"/> of an offset in the file's text (inside a line break: its line's end).</summary>
    public int NormalizedOffset(int original)
    {
        original = Math.Clamp(original, 0, _original.Length);
        if (!HasCrLf)
        {
            return original;
        }

        var index = OriginalStarts.BinarySearch(original);
        var line = index >= 0 ? index : ~index - 1;
        return Starts[line] + Math.Min(original - OriginalStarts[line], LineLength(line));
    }

    private List<int> Starts => _starts ??= LineStarts(Text);

    private List<int> OriginalStarts => _originalStarts ??= LineStarts(_original);

    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var newline = text.IndexOf('\n'); newline >= 0; newline = text.IndexOf('\n', newline + 1))
        {
            starts.Add(newline + 1);
        }

        return starts;
    }

    /// <summary>The longest text a row shows of its line, trimmed.</summary>
    private const int MaxShown = 400;

    /// <summary>
    /// Find in Files' rows for <paramref name="path"/>'s text: one per line that a match starts on, with its trimmed text
    /// and every match that starts on it highlighted (up to the line's end); the row's column and length are its first
    /// match's (a length over several lines selects all of it). Empty matches find nothing. Stops when
    /// <paramref name="visit"/> returns false; throws <see cref="RegexMatchTimeoutException"/> when the pattern runs too long.
    /// </summary>
    public void Rows(string path, Regex regex, Func<FindResultRow, bool> visit, int from = 0, int line = -1)
    {
        var rowLine = -1;
        Match? first = null;
        List<int>? highlights = null;
        var lineStart = 0;
        var lineLength = 0;
        var indent = 0;
        var shown = string.Empty;

        FindResultRow Row() => new(path, rowLine + 1, first!.Index - lineStart, OriginalOffset(first.Index + first.Length) - OriginalOffset(first.Index), shown, false) { Highlights = highlights };

        for (var match = regex.Match(Text, from); match.Success; match = match.NextMatch())
        {
            if (match.Length == 0)
            {
                continue; // an empty match (^, \b…) finds nothing to show
            }

            var at = LineOf(match.Index);
            if (line >= 0 && at != line)
            {
                break; // one line's row only
            }

            if (at != rowLine)
            {
                if (first is not null && !visit(Row()))
                {
                    return;
                }

                rowLine = at;
                first = match;
                highlights = [];
                lineStart = Starts[at];
                lineLength = LineLength(at);
                var text = Text.AsSpan(lineStart, lineLength);
                indent = text.Length - text.TrimStart().Length;
                shown = text.Trim().ToString();
                if (shown.Length > MaxShown)
                {
                    shown = shown[..MaxShown] + "…";
                }
            }

            var start = match.Index - lineStart - indent;
            var end = Math.Min(match.Index + match.Length - lineStart, lineLength) - indent;
            for (var i = Math.Max(0, start); i < Math.Min(end, Math.Min(shown.Length, MaxShown)); i++)
            {
                highlights!.Add(i);
            }
        }

        if (first is not null)
        {
            visit(Row());
        }
    }

    /// <summary>The row of a line (zero-based) that a match starts on, or null.</summary>
    public FindResultRow? RowOf(string path, Regex regex, int line)
    {
        FindResultRow? row = null;
        Rows(path, regex, r =>
        {
            row = r;
            return false;
        }, LineStart(line), line);
        return row;
    }
}
