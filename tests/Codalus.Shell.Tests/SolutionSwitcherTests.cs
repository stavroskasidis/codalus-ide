using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Codalus.Shell.Tests;

/// <summary>
/// The solution switcher: the solution's name in the title bar lists the recent solutions (at most ten, the open one left
/// out), and picking one asks whether to open it in this window or in a new one.
/// </summary>
public sealed class SolutionSwitcherTests
{
    private static async Task<(ShellFixture Fixture, string Current)> OpenFolderAsync()
    {
        var f = ShellFixture.Create();
        f.Shell.Trust.Trust(f.UserData);
        var current = Directory.CreateDirectory(Path.Combine(f.UserData, "work", "Current")).FullName;
        await f.Shell.OpenFolderWorkspaceAsync(current);
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Solution is { IsFolder: true } && f.Shell.Toolbar.HasSolution, seconds: 60);
        return (f, current);
    }

    private static Button Switcher(ShellFixture f) =>
        f.Window.TitleBar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SolutionSwitcher");

    private static List<MenuItem> OpenMenu(ShellFixture f)
    {
        Switcher(f).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); // as a click on the solution's name
        Assert.NotNull(f.Window.SolutionSwitcherMenu);
        return [.. f.Window.SolutionSwitcherMenu!.Items.OfType<MenuItem>()];
    }

    [AvaloniaFact]
    public async Task The_switcher_shows_the_solutions_name_and_lists_the_ten_most_recent_without_the_open_one()
    {
        var (f, current) = await OpenFolderAsync();
        await using var _ = f;

        var switcher = Switcher(f);
        Assert.True(switcher.IsEffectivelyVisible);
        Assert.Equal("Current", switcher.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "SolutionNameText").Text);

        var others = Enumerable.Range(0, 12).Select(i => Path.Combine(f.UserData, "work", $"App{i}", $"App{i}.slnx")).ToList();
        foreach (var path in others)
        {
            f.Shell.Recent.Add(path);
        }

        f.Shell.Recent.Add(current); // the open one, most recent: not listed

        var items = OpenMenu(f);
        Assert.Equal(Enumerable.Range(2, 10).Reverse().Select(i => $"App{i}.slnx"), items.Select(i => (string)i.Header!));
        Assert.Equal(others[11], ToolTip.GetTip(items[0]));
        Assert.All(items, i => Assert.True(i.IsEnabled));
        Assert.Equal(50, Codalus.Workbench.Projects.RecentSolutions.Max); // the history itself stays longer
        Assert.Equal(13, f.Shell.Recent.Entries.Count);
    }

    [AvaloniaFact]
    public async Task With_no_other_recent_solution_the_switcher_says_so()
    {
        var (f, _) = await OpenFolderAsync();
        await using var __ = f;

        var item = Assert.Single(OpenMenu(f));
        Assert.False(item.IsEnabled);
        Assert.Equal("No other recent solutions", item.Header);
    }

    [AvaloniaFact]
    public async Task Picking_an_entry_asks_and_opens_it_in_this_window_in_a_new_window_or_not_at_all()
    {
        var (f, current) = await OpenFolderAsync();
        await using var _ = f;
        var started = new List<string>();
        f.Shell.NewWindowStarter = started.Add;
        var other = Directory.CreateDirectory(Path.Combine(f.UserData, "work", "Other")).FullName;
        f.Shell.Recent.Add(other);
        f.Shell.Recent.Add(current);

        // Cancel: nothing opens.
        var entry = Assert.Single(OpenMenu(f));
        Assert.Equal("Other", entry.Header);
        entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        Assert.Equal(["Cancel", "New Window", "This Window"], f.Shell.Dialogs.Buttons.Select(b => b.Label).Order(StringComparer.Ordinal));
        Assert.Contains(other, f.Shell.Dialogs.Message, StringComparison.Ordinal);
        f.Shell.Dialogs.Cancel();
        await ShellFixture.PumpUntil(() => !f.Shell.Dialogs.IsOpen);
        Assert.Empty(started);
        Assert.Equal(current, f.Shell.Solutions.Solution!.Path);

        // New Window: another codalus starts on it; this window keeps its folder.
        var picking = f.Shell.SwitchToRecentAsync(other);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        f.Shell.Dialogs.Buttons.Single(b => b.Label == "New Window").Command.Execute(null);
        await picking;
        Assert.Equal([other], started);
        Assert.Equal(current, f.Shell.Solutions.Solution!.Path);

        // This Window: it opens here, in place of the open one, which the switcher now lists.
        picking = f.Shell.SwitchToRecentAsync(other);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        f.Shell.Dialogs.Buttons.Single(b => b.Label == "This Window").Command.Execute(null);
        await picking;
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Solution?.Path == other, seconds: 60);
        Assert.Single(started);
        Assert.Equal([current], f.Shell.SolutionSwitcherEntries.Select(e => e.Path));
        await ShellFixture.PumpUntil(() => f.Shell.Toolbar.SolutionName == "Other");
    }

    [AvaloniaFact]
    public async Task An_entry_that_is_gone_starts_no_new_window_and_is_offered_for_removal()
    {
        var (f, current) = await OpenFolderAsync();
        await using var _ = f;
        var started = new List<string>();
        f.Shell.NewWindowStarter = started.Add;
        var gone = Path.Combine(f.UserData, "gone", "Gone.slnx");
        f.Shell.Recent.Add(gone);

        var picking = f.Shell.SwitchToRecentAsync(gone);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        f.Shell.Dialogs.Buttons.Single(b => b.Label == "New Window").Command.Execute(null);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen && f.Shell.Dialogs.Message.Contains("isn't there anymore", StringComparison.Ordinal));
        f.Shell.Dialogs.Accept();
        await picking;

        Assert.Empty(started);
        Assert.DoesNotContain(gone, f.Shell.Recent.Items);
        Assert.Equal(current, f.Shell.Solutions.Solution!.Path);
    }
}
