using Avalonia.Controls;
using Avalonia.Interactivity;
using Codalus.Shell.Views;

namespace Codalus.Shell.Infrastructure;

/// <summary>
/// The solution switcher in the shipped app: a click on the solution's name in the title bar lists the recent solutions
/// (the open one left out), and picking one asks This Window, New Window or Cancel. The step cancels, so the open solution
/// stays for the steps after it. Photographed as <c>smoke-test-solution-switcher.png</c> with the question showing.
/// </summary>
internal sealed partial class SmokeTest
{
    private async Task SolutionSwitcherStepAsync()
    {
        if (window is not MainWindow main)
        {
            throw new SmokeFailure("the smoke test's window is not the main window");
        }

        var open = shell.Solutions.Solution?.Path ?? throw new SmokeFailure("no solution is open");
        var other = Path.Combine(samples, "BuildAndRun", "BuildAndRun.slnx");
        shell.Recent.Add(other);
        shell.Recent.Add(open);

        Check(main.SolutionSwitcher.IsEffectivelyVisible, "the solution's name shows in the title bar");
        main.SolutionSwitcher.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => main.SolutionSwitcherMenu is { IsOpen: true }, "a click on the solution's name opens the switcher").ConfigureAwait(true);
        var items = main.SolutionSwitcherMenu!.Items.OfType<MenuItem>().ToList();
        Check(items.Count is > 0 and <= Codalus.Workbench.Projects.RecentSolutions.SwitcherMax, $"the switcher lists 1 to {Codalus.Workbench.Projects.RecentSolutions.SwitcherMax} entries (found {items.Count})");
        Check(items.All(i => !string.Equals(ToolTip.GetTip(i) as string, open, StringComparison.Ordinal)), "the open solution isn't listed");
        var entry = items.FirstOrDefault(i => string.Equals(ToolTip.GetTip(i) as string, other, StringComparison.Ordinal))
            ?? throw new SmokeFailure($"the switcher lists {other}");

        entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        main.SolutionSwitcherMenu?.Close();
        await WaitAsync(() => shell.Dialogs.IsOpen, "picking an entry asks where to open it").ConfigureAwait(true);
        var buttons = shell.Dialogs.Buttons.Select(b => b.Label).Order(StringComparer.Ordinal).ToList();
        Check(buttons.SequenceEqual(["Cancel", "New Window", "This Window"], StringComparer.Ordinal), $"the question offers This Window, New Window and Cancel (found {string.Join(", ", buttons)})");
        await RenderedAsync().ConfigureAwait(true);
        Screenshot("smoke-test-solution-switcher.png");

        shell.Dialogs.Cancel();
        await WaitAsync(() => !shell.Dialogs.IsOpen, "Cancel closes the question").ConfigureAwait(true);
        Check(shell.Solutions.Solution?.Path == open, "Cancel leaves the open solution as it was");
    }
}
