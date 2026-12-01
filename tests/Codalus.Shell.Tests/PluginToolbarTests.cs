using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Codalus.Shell.Views;

namespace Codalus.Shell.Tests;

/// <summary>
/// Plugins' controls on toolbars and the status bar (plugin API 1.5.0) with samples/plugins/HelloWorld: its own toolbar's
/// drop-down, search box, check box, menu button and label, a button on the standard toolbar and a drop-down in the status
/// bar. Each runs its command with the user's value, and the plugin's answers (Window.SetToolbarItem) show.
/// </summary>
public sealed class PluginToolbarTests
{
    [AvaloniaFact]
    public async Task A_plugins_toolbar_controls_run_its_commands_with_the_users_values()
    {
        await using var f = ShellFixture.Create(builtInPlugins: Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "HelloWorld", "bin", ShellFixture.Configuration, "net10.0"));

        // From the manifest, before the plugin runs: its toolbar after the standard toolbar's buttons, its button on the
        // standard toolbar, and its drop-down in the status bar.
        await ShellFixture.PumpUntil(() => Find<ComboBox>(f, "greeting") is not null && Find<ComboBox>(f, "mood") is not null, seconds: 30);
        var groups = f.Shell.Toolbar.PluginGroups;
        Assert.Equal([null, "Hello"], groups.Select(g => g.Title));
        Assert.Equal(["sayHello"], groups[0].Controls.Select(Avalonia.Automation.AutomationProperties.GetAutomationId));
        Assert.Equal(["greeting", "search", "loud", "more", "said"], groups[1].Controls.Select(Avalonia.Automation.AutomationProperties.GetAutomationId));
        Assert.Contains(f.Shell.StatusBar.PluginRight, c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == "mood");
        Assert.Contains(f.Window.GetVisualDescendants().OfType<StandardToolbar>().Single().GetVisualDescendants(), c => c is ComboBox box && box.Name == "plugin_greeting");
        var greeting = Find<ComboBox>(f, "greeting")!;
        Assert.Equal(["Hello", "Hi", "Ahoy"], greeting.Items.OfType<string>());
        Assert.Equal("Hello", greeting.SelectedItem);
        Assert.Equal("Nothing said yet", Find<TextBlock>(f, "said")!.Text);

        // Choosing a greeting runs hello.chooseGreeting with it: the plugin sets the label and the status bar's drop-down.
        greeting.SelectedItem = "Ahoy";
        await ShellFixture.PumpUntil(() => Find<TextBlock>(f, "said")?.Text == "Greeting: Ahoy", seconds: 60);
        await ShellFixture.PumpUntil(() => Find<ComboBox>(f, "mood")?.SelectedItem as string == "Ahoy");

        // The search box runs hello.search with its text on Enter.
        var search = Find<TextBox>(f, "search")!;
        Assert.Equal("Search greetings", search.PlaceholderText);
        search.Text = "h";
        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await ShellFixture.PumpUntil(() => Find<TextBlock>(f, "said")?.Text == "Found: Hello, Hi, Ahoy", seconds: 30);

        // The check box runs hello.toggleLoud with true or false.
        Find<CheckBox>(f, "loud")!.IsChecked = true;
        await ShellFixture.PumpUntil(() => Find<TextBlock>(f, "said")?.Text == "LOUD", seconds: 30);

        // The menu button lists its commands by their titles.
        var more = Find<DropDownButton>(f, "more")!;
        var flyout = (MenuFlyout)more.Flyout!;
        flyout.ShowAt(more);
        await ShellFixture.PumpUntil(() => flyout.Items.Count == 2);
        Assert.Equal(["Say Hello", "Ask for a Choice, a Folder and a File"], flyout.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => i.Header?.ToString()));
        flyout.Hide();
    }

    private static T? Find<T>(ShellFixture f, string id)
        where T : Control =>
        f.Window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => Avalonia.Automation.AutomationProperties.GetAutomationId(c) == id);
}
