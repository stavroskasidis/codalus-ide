using System.Globalization;
using Codalus.Workbench.Git;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Testing;

namespace Codalus.Shell.Editor;

/// <summary>
/// The CodeLens entries the editor adds to the language service's (deferred from M12a): a member's Git history from
/// blame (the last author and when, and how many authors and changes) and a test's or test class's last outcome.
/// </summary>
public static class LensDetails
{
    /// <summary>
    /// The history of lines <paramref name="startLine"/>–<paramref name="endLine"/> (one-based): <c>Ada, 3 days ago</c>
    /// and <c>2 authors, 5 changes</c>; null when no committed line is in the range.
    /// </summary>
    public static string? Git(IReadOnlyList<BlameRange> blame, int startLine, int endLine, DateTimeOffset now) =>
        History([.. blame.Where(r => !r.IsUncommitted && r.StartLine <= endLine && r.StartLine + r.LineCount - 1 >= startLine)], now);

    /// <summary>The history of <paramref name="committed"/> blame ranges (a member's, <see cref="GitLensIndex"/>); null without any.</summary>
    internal static string? History(IReadOnlyList<BlameRange> committed, DateTimeOffset now)
    {
        if (committed.Count == 0)
        {
            return null;
        }

        var latest = committed.MaxBy(r => r.Date)!;
        var authors = committed.Select(r => r.Author).Distinct(StringComparer.Ordinal).Count();
        var changes = committed.Select(r => r.Commit).Distinct(StringComparer.Ordinal).Count();
        return Localizer.Format("msg.lensDetails.history", "{0}, {1} | {2}, {3}", latest.Author, Ago(now - latest.Date),
            authors == 1 ? Localizer.Get("msg.lensDetails.oneAuthor", "1 author") : Localizer.Format("msg.lensDetails.authors", "{0} authors", authors),
            changes == 1 ? Localizer.Get("msg.lensDetails.oneChange", "1 change") : Localizer.Format("msg.lensDetails.changes", "{0} changes", changes));
    }

    /// <summary>A test's last outcome (<c>✓ Passed</c>), or a class's (<c>3/4 passing</c>); null for other nodes.</summary>
    public static string? Tests(TestNode node)
    {
        if (node.IsLeaf)
        {
            return node.Outcome switch
            {
                TestOutcome.Passed => node.Result?.Duration is { } duration ? Localizer.Format("msg.lensDetails.passedIn", "✓ Passed ({0})", Duration(duration)) : Localizer.Get("msg.lensDetails.passed", "✓ Passed"),
                TestOutcome.Failed or TestOutcome.Errored => Localizer.Get("msg.lensDetails.failed", "✗ Failed"),
                TestOutcome.Skipped => Localizer.Get("msg.lensDetails.skipped", "Skipped"),
                TestOutcome.Running or TestOutcome.Queued => Localizer.Get("msg.lensDetails.running", "Running…"),
                _ => Localizer.Get("msg.lensDetails.notRun", "Not run"),
            };
        }

        var leaves = node.Leaves().ToList();
        if (leaves.Count == 0)
        {
            return null;
        }

        var ran = leaves.Count(l => l.Outcome is TestOutcome.Passed or TestOutcome.Failed or TestOutcome.Errored);
        if (ran == 0)
        {
            return leaves.Count == 1 ? Localizer.Get("msg.lensDetails.oneTestNotRun", "1 test, not run") : Localizer.Format("msg.lensDetails.testsNotRun", "{0} tests, not run", leaves.Count);
        }

        var failed = leaves.Count(l => l.Outcome.IsFailure());
        var passed = leaves.Count(l => l.Outcome == TestOutcome.Passed);
        return failed > 0
            ? Localizer.Format("msg.lensDetails.passingWithFailures", "✗ {0}/{1} passing", passed, leaves.Count)
            : Localizer.Format("msg.lensDetails.passing", "✓ {0}/{1} passing", passed, leaves.Count);
    }

    /// <summary><c>just now</c>, <c>5 minutes ago</c>, <c>yesterday</c>, <c>3 months ago</c>…</summary>
    public static string Ago(TimeSpan elapsed) => elapsed switch
    {
        { TotalMinutes: < 1 } => Localizer.Get("msg.editingSafety.justNow", "just now"),
        { TotalHours: < 1 } => (int)elapsed.TotalMinutes is var minutes && minutes == 1 ? Localizer.Get("msg.lensDetails.oneMinuteAgo", "1 minute ago") : Localizer.Format("msg.lensDetails.minutesAgo", "{0} minutes ago", minutes),
        { TotalDays: < 1 } => (int)elapsed.TotalHours is var hours && hours == 1 ? Localizer.Get("msg.lensDetails.oneHourAgo", "1 hour ago") : Localizer.Format("msg.lensDetails.hoursAgo", "{0} hours ago", hours),
        { TotalDays: < 2 } => Localizer.Get("msg.lensDetails.yesterday", "yesterday"),
        { TotalDays: < 31 } => Localizer.Format("msg.lensDetails.daysAgo", "{0} days ago", (int)elapsed.TotalDays),
        { TotalDays: < 365 } => (int)(elapsed.TotalDays / 30.4) is var months && months == 1 ? Localizer.Get("msg.lensDetails.oneMonthAgo", "1 month ago") : Localizer.Format("msg.lensDetails.monthsAgo", "{0} months ago", months),
        _ => (int)(elapsed.TotalDays / 365.25) is var years && years == 1 ? Localizer.Get("msg.lensDetails.oneYearAgo", "1 year ago") : Localizer.Format("msg.lensDetails.yearsAgo", "{0} years ago", years),
    };

    private static string Duration(TimeSpan duration) =>
        duration.TotalSeconds < 1
            ? ((int)Math.Round(duration.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture) + " ms"
            : duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";
}
