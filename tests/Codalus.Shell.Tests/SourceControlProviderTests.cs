using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Menus;

namespace Codalus.Shell.Tests;

/// <summary>Plugins' source control providers in the Source Control Providers window (plugin API 1.0, M22a).</summary>
public sealed class SourceControlProviderTests
{
    [AvaloniaFact]
    public async Task The_window_shows_a_providers_files_commits_and_opens_a_files_diff()
    {
        await using var f = ShellFixture.Create(builtInPlugins: Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "HelloWorld", "bin", ShellFixture.Configuration, "net10.0"));
        var folder = Path.Combine(f.UserData, "tracked");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "a.txt"), "the new a\n");
        File.WriteAllText(Path.Combine(folder, "b.txt"), "b\n");

        await f.WhenEnabledAsync("hello.startScm", seconds: 60); // the plugin registers it as it activates
        _ = f.Shell.Workbench.Commands.ExecuteAsync("hello.startScm", [JsonSerializer.SerializeToElement(folder)], CancellationToken.None);
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.SourceControls.Any(s => s.Groups.Count == 1), seconds: 60);
        f.Shell.Layout.ShowToolWindow(ShellHost.SourceControlProvidersWindow);

        string Text()
        {
            var root = f.Shell.SourceControlView();
            static IEnumerable<string> Walk(Codalus.Plugins.Protocol.ViewNodeDto node) =>
                new[] { node.Text, node.Value }.Where(t => t is not null).Select(t => t!).Concat((node.Rows ?? []).SelectMany(r => r)).Concat((node.Children ?? []).SelectMany(Walk));
            return string.Join(" | ", Walk(root));
        }

        Assert.Contains("Hello Source Control", Text(), StringComparison.Ordinal);
        Assert.Contains("Changes (2)", Text(), StringComparison.Ordinal);
        Assert.Contains("a.txt", Text(), StringComparison.Ordinal);

        // The commit box and button: the provider records the commit and says so.
        await f.Shell.OnSourceControlEventAsync("accept:hello-scm", "click", null, null);
        Assert.Contains("no commits", Text(), StringComparison.Ordinal); // no message, no commit
        await f.Shell.OnSourceControlEventAsync("message:hello-scm", "change", "fix the thing", null);
        await f.Shell.OnSourceControlEventAsync("accept:hello-scm", "click", null, null);
        await ShellFixture.PumpUntil(() => Text().Contains("last: fix the thing", StringComparison.Ordinal), seconds: 30);

        // Opening a file compares it with the provider's original.
        await f.Shell.OnSourceControlEventAsync("group:hello-scm:changes", "activate", null, 0);
        await ShellFixture.PumpUntil(() => f.Shell.Layout.ActiveDocument is DiffDocument, seconds: 30);
        Assert.Contains("a.txt", f.Shell.Layout.ActiveDocument!.Title, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task A_files_menu_runs_the_plugins_commands_with_its_path_group_and_provider()
    {
        await using var f = ShellFixture.Create(builtInPlugins: Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "HelloWorld", "bin", ShellFixture.Configuration, "net10.0"));
        var folder = Path.Combine(f.UserData, "tracked");
        Directory.CreateDirectory(folder);
        var a = Path.Combine(folder, "a.txt");
        var b = Path.Combine(folder, "b.txt");
        File.WriteAllText(a, "a\n");
        File.WriteAllText(b, "b\n");

        await f.WhenEnabledAsync("hello.startScm", seconds: 60);
        _ = f.Shell.Workbench.Commands.ExecuteAsync("hello.startScm", [JsonSerializer.SerializeToElement(folder)], CancellationToken.None);
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.SourceControls.Any(s => s.Groups.Count == 1 && s.Groups[0].Resources.Length == 2), seconds: 60);
        f.Shell.Layout.ShowToolWindow(ShellHost.SourceControlProvidersWindow);
        const string Changes = "group:hello-scm:changes";

        // The plugin's entry shows for its own provider's files, with the menu's keys: not for another provider's.
        Assert.Contains(f.Shell.SourceControlResourceMenuItems(Changes, 0), i => i.Command == "hello.forgetScmFile");
        Assert.DoesNotContain(f.Shell.Workbench.Menus.GetItems(MenuLocations.SourceControlResource, f.Shell.SourceControlResourceScope("other-scm", "changes", "M")), i => i.Command == "hello.forgetScmFile");
        Assert.DoesNotContain(f.Shell.Workbench.Menus.GetItems(MenuLocations.SourceControlResource, f.Shell.SourceControlResourceScope("hello-scm", "changes", "A")), i => i.Command == "hello.forgetScmFile");
        Assert.Empty(f.Shell.SourceControlResourceMenuItems(Changes, 2)); // no such row
        Assert.Empty(f.Shell.SourceControlResourceMenuItems("message:hello-scm", 0));

        // Right-clicking a row in the window selects it and opens its menu (from the keyboard: under the row).
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<ListBox>().Any(l => Avalonia.Automation.AutomationProperties.GetName(l) == Changes && l.ContainerFromIndex(1) is not null));
        var list = f.Window.GetVisualDescendants().OfType<ListBox>().First(l => Avalonia.Automation.AutomationProperties.GetName(l) == Changes);
        var request = new ContextRequestedEventArgs();
        list.ContainerFromIndex(1)!.RaiseEvent(request);
        Assert.True(request.Handled);
        Assert.Equal(1, list.SelectedIndex);

        // The menu's entry runs the command on that file: the provider leaves it out.
        var menu = f.Shell.SourceControlResourceMenu(Changes, 0);
        Assert.NotNull(menu);
        var forget = menu.Items.OfType<Avalonia.Controls.MenuItem>().Single(i => Avalonia.Automation.AutomationProperties.GetName(i)?.Contains("Forget", StringComparison.Ordinal) == true);
        forget.Command!.Execute(null);
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.SourceControls.Single().Groups[0].Resources is [{ Path: var only }] && only == b, seconds: 30);

        // Its arguments: the path, the group's id and the provider's id.
        var result = await f.Shell.Workbench.Commands.ExecuteAsync("hello.forgetScmFile", ShellHost.SourceControlResourceArguments("hello-scm", "changes", b), CancellationToken.None);
        Assert.Equal("hello-scm/changes: b.txt", result!.Value.GetString());
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.SourceControls.Single().Groups[0].Resources.Length == 0, seconds: 30);
    }

    [AvaloniaFact]
    public async Task A_plugin_opens_a_providers_file_compared_with_its_original()
    {
        await using var f = ShellFixture.Create(builtInPlugins: Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "HelloWorld", "bin", ShellFixture.Configuration, "net10.0"));
        var folder = Path.Combine(f.UserData, "tracked");
        Directory.CreateDirectory(folder);
        var a = Path.Combine(folder, "a.txt");
        File.WriteAllText(a, "the new a\n");
        await f.WhenEnabledAsync("hello.startScm", seconds: 60);
        _ = f.Shell.Workbench.Commands.ExecuteAsync("hello.startScm", [JsonSerializer.SerializeToElement(folder)], CancellationToken.None);
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.SourceControls.Any(s => s.Groups.Count == 1), seconds: 60);

        // sourceControl.openChange (plugin API 1.4.0): the provider's id and the path, as a plugin's own window calls it.
        await f.Shell.Workbench.Commands.ExecuteAsync(ShellHost.OpenSourceControlChangeCommand, [JsonSerializer.SerializeToElement("hello-scm"), JsonSerializer.SerializeToElement(a)], CancellationToken.None);
        await ShellFixture.PumpUntil(() => f.Shell.Layout.ActiveDocument is DiffDocument, seconds: 30);
        Assert.Contains("a.txt", f.Shell.Layout.ActiveDocument!.Title, StringComparison.Ordinal);

        await Assert.ThrowsAnyAsync<ArgumentException>(() => f.Shell.Workbench.Commands.ExecuteAsync(ShellHost.OpenSourceControlChangeCommand, [JsonSerializer.SerializeToElement("other-scm"), JsonSerializer.SerializeToElement(a)], CancellationToken.None));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => f.Shell.Workbench.Commands.ExecuteAsync(ShellHost.OpenSourceControlChangeCommand, [], CancellationToken.None));
    }

    [AvaloniaFact]
    public async Task A_plugin_opens_two_texts_of_a_file_in_the_diff()
    {
        await using var f = ShellFixture.Create();
        var path = Path.Combine(f.UserData, "Program.cs");

        // workbench.openDiff (plugin API 1.5.0): the file, then each side's title and text.
        await f.Shell.Workbench.Commands.ExecuteAsync(ShellHost.OpenTextDiffCommand, [.. new[] { path, "Program.cs;C12", "class A {}\n", "Shelved", "class B {}\n" }.Select(a => JsonSerializer.SerializeToElement(a))], CancellationToken.None);

        await ShellFixture.PumpUntil(() => f.Shell.Layout.ActiveDocument is DiffDocument, seconds: 30);
        var diff = ((DiffDocument)f.Shell.Layout.ActiveDocument!).ViewModel;
        Assert.Equal("Program.cs;C12", diff.OldTitle);
        Assert.Equal("Shelved", diff.NewTitle);
        await Assert.ThrowsAnyAsync<ArgumentException>(() => f.Shell.Workbench.Commands.ExecuteAsync(ShellHost.OpenTextDiffCommand, [JsonSerializer.SerializeToElement(path)], CancellationToken.None));
    }
}
