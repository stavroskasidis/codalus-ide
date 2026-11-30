using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Views;

namespace Codalus.Shell.Tests;

/// <summary>
/// Declarative views and custom editors (plugin API 1.0, M22a) with samples/plugins/TodoBoard: a <c>*.todos.json</c>
/// file opens in the plugin's board, its events reach the plugin, its new text saves, and its tool window follows.
/// </summary>
public sealed class DeclarativeViewTests
{

    [AvaloniaFact]
    public async Task A_custom_editor_shows_the_plugins_view_and_saves_its_text()
    {
        await using var f = ShellFixture.Create(builtInPlugins: Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "TodoBoard", "bin", ShellFixture.Configuration, "net10.0"));
        var file = Path.Combine(f.UserData, "chores.todos.json");
        File.WriteAllText(file, """[ { "title": "Water the plants", "done": false }, { "title": "Buy milk", "done": true } ]""");

        // The file opens in the board, not the text editor.
        Assert.Null(await f.Shell.OpenFileAsync(file));
        await ShellFixture.PumpUntil(() => f.Shell.Layout.ActiveDocument is CustomEditorDocument, seconds: 60);
        var document = (CustomEditorDocument)f.Shell.Layout.ActiveDocument!;
        Assert.Equal("Todo Board", document.Editor.DisplayName);
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.GetView(document.ViewId) is not null, seconds: 60);

        // Rendered with the shell's controls: the table has the file's two items.
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<Controls.DeclarativeView>().Any(v => v.Root is not null));
        var list = f.Window.GetVisualDescendants().OfType<ListBox>().First(l => Avalonia.Automation.AutomationProperties.GetName(l) == "items");
        Assert.Equal(2, list.ItemCount);

        // Selecting the first item and checking it: the plugin gives the file's new text, and the document is modified.
        list.SelectedIndex = 0;
        await ShellFixture.PumpUntil(() => Text(f, document.ViewId).Contains("Done: Water the plants", StringComparison.Ordinal));
        await f.Shell.Plugins.SendViewEventAsync(new ViewEventParams(document.ViewId, "done", "change", "true", null), CancellationToken.None);
        await ShellFixture.PumpUntil(() => document.IsModified);
        Assert.Contains("2 of 2 done", Text(f, document.ViewId), StringComparison.Ordinal);

        // A new item from the text box.
        await f.Shell.Plugins.SendViewEventAsync(new ViewEventParams(document.ViewId, "new", "change", "Call the vet", null), CancellationToken.None);
        await ShellFixture.PumpUntil(() => Text(f, document.ViewId).Contains("2 of 3 done", StringComparison.Ordinal));
        await ShellFixture.PumpUntil(() => document.PendingText?.Contains("Call the vet", StringComparison.Ordinal) == true);

        // Saved: the file has the plugin's text.
        await f.Shell.SaveActiveDocumentAsync();
        Assert.False(document.IsModified);
        var saved = File.ReadAllText(file);
        Assert.Contains("\"Call the vet\"", saved, StringComparison.Ordinal);
        Assert.Contains("\"done\": true", saved, StringComparison.Ordinal);

        // The plugin's tool window (kind "view") lists the open board.
        Assert.Contains("chores.todos.json", Text(f, "todoboard.summary"), StringComparison.Ordinal);

        // Reopen With Text Editor: the same file as text; the board's view goes.
        await f.RunAsync(ShellHost.ReopenWithTextEditorCommand);
        await ShellFixture.PumpUntil(() => f.Shell.ActiveEditor?.Model.Path == file);
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.GetView(document.ViewId) is null);
        await ShellFixture.PumpUntil(() => !Text(f, "todoboard.summary").Contains("chores.todos.json", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_plugin_views_rows_have_the_plugins_menu_on_one_row_or_several()
    {
        await using var f = ShellFixture.Create(builtInPlugins: Path.Combine(ShellFixture.RepoRoot, "samples", "plugins", "TodoBoard", "bin", ShellFixture.Configuration, "net10.0"));
        var file = Path.Combine(f.UserData, "chores.todos.json");
        File.WriteAllText(file, """[ { "title": "Water the plants", "done": false }, { "title": "Buy milk", "done": true }, { "title": "Call the vet", "done": false } ]""");
        Assert.Null(await f.Shell.OpenFileAsync(file));
        await ShellFixture.PumpUntil(() => f.Shell.Layout.ActiveDocument is CustomEditorDocument, seconds: 60);
        var document = (CustomEditorDocument)f.Shell.Layout.ActiveDocument!;
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.GetView(document.ViewId) is not null, seconds: 60);

        // The table's row ids and contexts reach the shell; when-clauses see the custom editor's view type, the table and
        // the row's context: an open item can be marked done, a done one not done, and both removed.
        var rows = ShellHost.PluginViewRows(f.Shell.Plugins.GetView(document.ViewId), "items", [0, 2]);
        Assert.NotNull(rows);
        Assert.Equal(["0", "2"], rows.Value.Ids);
        Assert.Equal("open", rows.Value.Context);
        Assert.Equal(["todoboard.markDone", "todoboard.remove"], Commands(f.Shell.PluginViewRowMenuItems("todoboard.board", document.ViewId, "items", [0])));
        Assert.Equal(["todoboard.markOpen", "todoboard.remove"], Commands(f.Shell.PluginViewRowMenuItems("todoboard.board", document.ViewId, "items", [1])));
        Assert.Empty(f.Shell.PluginViewRowMenuItems("todoboard.summary", document.ViewId, "items", [0])); // another view
        Assert.Empty(f.Shell.PluginViewRowMenuItems("todoboard.board", document.ViewId, "items", [3])); // no such row
        Assert.Null(ShellHost.PluginViewRows(f.Shell.Plugins.GetView(document.ViewId), "boards", [0])); // no such table

        // Two rows selected (the table is multi-select), then right-clicking one of them keeps both and opens the menu.
        await ShellFixture.PumpUntil(() => Items(f)?.ContainerFromIndex(2) is not null);
        var list = Items(f)!;
        Assert.Equal(SelectionMode.Multiple, list.SelectionMode);
        list.Selection.Select(0);
        list.Selection.Select(2);
        var request = new ContextRequestedEventArgs();
        list.ContainerFromIndex(2)!.RaiseEvent(request);
        Assert.True(request.Handled);
        Assert.Equal([0, 2], list.Selection.SelectedIndexes.Order());

        // Its Mark Done marks both: the command gets the view, the table and both rows' ids.
        var args = ShellHost.PluginViewRowArguments(document.ViewId, "items", ["2", "0"]);
        Assert.Equal([document.ViewId, "items"], args[..2].Select(a => a.GetString()));
        Assert.Equal(["2", "0"], args[2].EnumerateArray().Select(a => a.GetString()));
        var menu = f.Shell.PluginViewRowMenu("todoboard.board", document.ViewId, "items", [2, 0]);
        Assert.NotNull(menu);
        var markDone = menu.Items.OfType<Avalonia.Controls.MenuItem>().Single(i => Avalonia.Automation.AutomationProperties.GetName(i)?.Contains("Mark Done", StringComparison.Ordinal) == true);
        markDone.Command!.Execute(null);
        await ShellFixture.PumpUntil(() => Text(f, document.ViewId).Contains("3 of 3 done", StringComparison.Ordinal), seconds: 30);
        Assert.True(document.IsModified);

        // The selection the plugin keeps comes back with the view: both rows are still selected.
        await ShellFixture.PumpUntil(() => Items(f)?.Selection.SelectedIndexes.Count == 2);
    }

    private static ListBox? Items(ShellFixture f) =>
        f.Window.GetVisualDescendants().OfType<ListBox>().FirstOrDefault(l => Avalonia.Automation.AutomationProperties.GetName(l) == "items");

    private static string[] Commands(IReadOnlyList<Codalus.Workbench.Menus.MenuItem> items) => [.. items.Select(i => i.Command)];

    /// <summary>A view's texts, its table cells included, in one string.</summary>
    private static string Text(ShellFixture f, string viewId)
    {
        static IEnumerable<string> Walk(ViewNodeDto? node) => node is null ? [] :
            new[] { node.Text, node.Value }.Where(t => t is not null).Select(t => t!)
                .Concat((node.Rows ?? []).SelectMany(r => r))
                .Concat((node.Children ?? []).SelectMany(Walk));
        return string.Join(" | ", Walk(f.Shell.Plugins.GetView(viewId)));
    }
}
