using System.Collections.ObjectModel;
using System.Globalization;
using Codalus.Shell.Infrastructure;

namespace Codalus.Shell.ViewModels;

/// <summary>
/// What Find shares, as in the classic IDE: the editor's find box (<see cref="Editor.FindWidget"/>, every editor's) and
/// the Find and Replace window (<see cref="FindReplaceViewModel"/>) search the same text with the same options and scope,
/// and remember the same searches and replacements, which are kept across restarts (<see cref="Capture"/>).
/// </summary>
public sealed class FindOptionsState : ObservableObject
{
    private const int MaxHistory = 20;

    /// <summary>The find box's width when it was never resized.</summary>
    public const double DefaultBoxWidth = 420;

    private string _query = string.Empty;
    private string _replaceWith = string.Empty;
    private bool _matchCase;
    private bool _wholeWord;
    private bool _useRegex;
    private bool _preserveCase;
    private string? _lookIn;
    private string _fileTypes = FindInFilesOptions.DefaultFileTypes;
    private double _boxWidth = DefaultBoxWidth;

    /// <summary>Searches made, newest first (the find boxes' drop-downs).</summary>
    public ObservableCollection<string> QueryHistory { get; } = [];

    /// <summary>Replacements made, newest first.</summary>
    public ObservableCollection<string> ReplaceHistory { get; } = [];

    public string Query
    {
        get => _query;
        set => SetField(ref _query, value ?? string.Empty);
    }

    public string ReplaceWith
    {
        get => _replaceWith;
        set => SetField(ref _replaceWith, value ?? string.Empty);
    }

    public bool MatchCase
    {
        get => _matchCase;
        set => SetField(ref _matchCase, value);
    }

    public bool WholeWord
    {
        get => _wholeWord;
        set => SetField(ref _wholeWord, value);
    }

    public bool UseRegex
    {
        get => _useRegex;
        set => SetField(ref _useRegex, value);
    }

    /// <summary>A replacement takes the case of what it replaces (<see cref="CasePreserving.Apply"/>).</summary>
    public bool PreserveCase
    {
        get => _preserveCase;
        set => SetField(ref _preserveCase, value);
    }

    /// <summary>
    /// One of <see cref="FindScopes"/> (the find box's <see cref="FindScopes.Selection"/> too), or a folder's path; the
    /// current document until one is chosen (Find and Replace has its own default until then, <see cref="IsLookInChosen"/>).
    /// </summary>
    public string LookIn
    {
        get => _lookIn ?? FindScopes.CurrentDocument;
        set => SetField(ref _lookIn, string.IsNullOrWhiteSpace(value) ? FindScopes.CurrentDocument : value);
    }

    /// <summary>Whether a scope was chosen, in a find box or in Find and Replace.</summary>
    public bool IsLookInChosen => _lookIn is not null;

    /// <summary>The <see cref="FileTypeFilter"/> patterns of a search of several files; empty: every file.</summary>
    public string FileTypes
    {
        get => _fileTypes;
        set => SetField(ref _fileTypes, value ?? string.Empty);
    }

    /// <summary>The find box's width (its grip resizes it).</summary>
    public double BoxWidth
    {
        get => _boxWidth;
        set => SetField(ref _boxWidth, double.IsFinite(value) ? Math.Max(value, 280) : DefaultBoxWidth);
    }

    /// <summary>The search as Find in Files runs it (the find box's <see cref="FindScopes.Selection"/> is the current document).</summary>
    public FindInFilesOptions Options => new(Query, MatchCase, WholeWord, UseRegex, LookIn == FindScopes.Selection ? FindScopes.CurrentDocument : LookIn, FileTypes, PreserveCase);

    /// <summary>Puts <paramref name="value"/> first in <paramref name="history"/> (once), keeping the newest few.</summary>
    public static void Remember(ObservableCollection<string> history, string value)
    {
        if (value.Length == 0 || history.Count > 0 && string.Equals(history[0], value, StringComparison.Ordinal))
        {
            return;
        }

        history.Remove(value);
        history.Insert(0, value);
        while (history.Count > MaxHistory)
        {
            history.RemoveAt(history.Count - 1);
        }
    }

    public FindStateSnapshot Capture() => new()
    {
        Queries = [.. QueryHistory],
        Replacements = [.. ReplaceHistory],
        MatchCase = MatchCase,
        WholeWord = WholeWord,
        UseRegex = UseRegex,
        PreserveCase = PreserveCase,
        BoxWidth = BoxWidth == DefaultBoxWidth ? null : BoxWidth,
    };

    public void Restore(FindStateSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return;
        }

        Fill(QueryHistory, snapshot.Queries);
        Fill(ReplaceHistory, snapshot.Replacements);
        MatchCase = snapshot.MatchCase;
        WholeWord = snapshot.WholeWord;
        UseRegex = snapshot.UseRegex;
        PreserveCase = snapshot.PreserveCase;
        if (snapshot.BoxWidth is { } width)
        {
            BoxWidth = width;
        }

        static void Fill(ObservableCollection<string> history, IReadOnlyList<string>? values)
        {
            history.Clear();
            foreach (var value in (values ?? []).Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).Take(MaxHistory))
            {
                history.Add(value);
            }
        }
    }
}

/// <summary>Find's state kept across restarts (the shell's state file): the histories, the options and the box's width.</summary>
public sealed record FindStateSnapshot
{
    public IReadOnlyList<string>? Queries { get; init; }

    public IReadOnlyList<string>? Replacements { get; init; }

    public bool MatchCase { get; init; }

    public bool WholeWord { get; init; }

    public bool UseRegex { get; init; }

    public bool PreserveCase { get; init; }

    public double? BoxWidth { get; init; }
}

/// <summary>Preserve case: a replacement written in the case of the text it replaces.</summary>
public static class CasePreserving
{
    /// <summary>
    /// <paramref name="replacement"/> in <paramref name="matched"/>'s case: all capitals (<c>VALUE</c> → <c>AMOUNT</c>),
    /// all small letters (<c>amount</c>), or a capital first (<c>Value</c> → <c>Amount</c>); otherwise as it is.
    /// </summary>
    public static string Apply(string matched, string replacement)
    {
        if (replacement.Length == 0 || !matched.Any(char.IsLetter))
        {
            return replacement;
        }

        var letters = matched.Where(char.IsLetter).ToList();
        if (letters.Count > 1 && letters.All(char.IsUpper))
        {
            return replacement.ToUpper(CultureInfo.CurrentCulture);
        }

        if (letters.All(char.IsLower))
        {
            return replacement.ToLower(CultureInfo.CurrentCulture);
        }

        var first = matched.First(char.IsLetter);
        if (char.IsUpper(first) && letters.Skip(1).All(char.IsLower))
        {
            var at = IndexOfLetter(replacement);
            return at < 0 ? replacement : replacement[..at] + char.ToUpper(replacement[at], CultureInfo.CurrentCulture) + replacement[(at + 1)..];
        }

        return replacement;
    }

    private static int IndexOfLetter(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsLetter(text[i]))
            {
                return i;
            }
        }

        return -1;
    }
}
