using Avalonia.Controls;
using Codalus.Shell.Controls;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Projects;

namespace Codalus.Shell;

/// <summary>
/// The solution switcher: the solution's name in the title bar opens a list of the recent solutions, projects and folders
/// (<see cref="RecentSolutions.SwitcherMax"/>, the open one left out). Picking one asks whether to open it in this window or
/// in a new one.
/// </summary>
public sealed partial class ShellHost
{
    /// <summary>The entries the switcher lists, most recently opened first.</summary>
    internal IReadOnlyList<RecentEntry> SolutionSwitcherEntries => RecentSolutions.ForSwitcher(Recent.Entries, Solutions.Solution?.Path);

    /// <summary>The switcher's menu: one entry per recent solution (its name, its path as the tooltip).</summary>
    internal ContextMenu CreateSolutionSwitcherMenu()
    {
        var menu = new ContextMenu();
        var entries = SolutionSwitcherEntries;
        if (entries.Count == 0)
        {
            var empty = MenuEntry.Create(Localizer.Get("msg.solutionSwitcher.empty", "No other recent solutions"), icon: null);
            empty.IsEnabled = false;
            menu.Items.Add(empty);
            return menu;
        }

        foreach (var entry in entries)
        {
            var path = entry.Path;
            var item = MenuEntry.Create(entry.Name, icon: null, click: () => _ = SwitchToRecentAsync(path));
            ToolTip.SetTip(item, path);
            menu.Items.Add(item);
        }

        return menu;
    }

    /// <summary>Opens a recent entry from the switcher, asking first whether in this window or in a new one.</summary>
    internal async Task SwitchToRecentAsync(string path)
    {
        var thisWindow = Localizer.Get("msg.solutionSwitcher.thisWindow", "This Window");
        var newWindow = Localizer.Get("msg.solutionSwitcher.newWindow", "New Window");
        var cancel = Localizer.Get("msg.solutionSwitcher.cancel", "Cancel");
        var choice = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Format("msg.solutionSwitcher.title", "Open {0}", Path.GetFileName(Path.TrimEndingDirectorySeparator(path))),
            Localizer.Format("msg.solutionSwitcher.message", "Open {0} in this window, closing the open solution, or in a new window?", path),
            [thisWindow, newWindow, cancel])
        {
            DefaultButton = thisWindow,
        }).ConfigureAwait(true);
        if (choice.Button == thisWindow)
        {
            await OpenRecentEntryAsync(path).ConfigureAwait(true);
        }
        else if (choice.Button == newWindow)
        {
            await OpenRecentEntryAsync(path, newWindow: true).ConfigureAwait(true);
        }
    }
}
