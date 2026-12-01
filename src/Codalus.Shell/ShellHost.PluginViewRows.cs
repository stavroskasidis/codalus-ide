using System.Text.Json;
using Avalonia.Controls;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.Views;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Menus;

namespace Codalus.Shell;

/// <summary>
/// A row's menu in a plugin's declarative view (plugin API 1.4.0): the manifest's menu location <c>view/row</c>, on the
/// tables of tool windows of kind <c>view</c> and of custom editors. Its commands get the view's id, the table's id and the
/// chosen rows' ids; its when-clauses read <c>view</c>, <c>viewTable</c> and <c>viewRowContext</c>.
/// </summary>
public sealed partial class ShellHost
{
    /// <summary>The context <c>view/row</c>'s when-clauses read: the global context with the view, the table and the row's context.</summary>
    internal Workbench.Context.IContextKeyReader PluginViewRowScope(string view, string table, string? rowContext)
    {
        var menuContext = new MenuContext();
        menuContext.Set("view", view);
        menuContext.Set("viewTable", table);
        menuContext.Set("viewRowContext", rowContext ?? string.Empty);
        return Workbench.Context.With(menuContext.Keys);
    }

    /// <summary>A <c>view/row</c> command's arguments: the view's id, the table's id and the rows' ids (an array).</summary>
    internal static JsonElement[] PluginViewRowArguments(string viewId, string table, IReadOnlyList<string> rowIds) =>
    [
        JsonSerializer.SerializeToElement(viewId, Docking.ShellJsonContext.Default.String),
        JsonSerializer.SerializeToElement(table, Docking.ShellJsonContext.Default.String),
        JsonSerializer.SerializeToElement(rowIds.ToArray(), Docking.ShellJsonContext.Default.StringArray),
    ];

    /// <summary>
    /// The rows' ids (the table's <c>RowIds</c>, else their indexes) and the first row's context, in a view's table; null
    /// when the table or a row isn't there.
    /// </summary>
    internal static (IReadOnlyList<string> Ids, string? Context)? PluginViewRows(ViewNodeDto? root, string table, IReadOnlyList<int> rows)
    {
        static ViewNodeDto? Find(ViewNodeDto? node, string id) =>
            node is null ? null
            : node.Kind is "table" or "tree" && node.Id == id ? node
            : (node.Children ?? []).Select(c => Find(c, id)).FirstOrDefault(n => n is not null);

        // A tree's rows are its items in pre-order (an item, then its children), as DeclarativeView counts them (API 1.5.0).
        static IEnumerable<ViewNodeDto> Items(IEnumerable<ViewNodeDto>? items) =>
            (items ?? []).SelectMany(i => new[] { i }.Concat(Items(i.Children)));

        if (Find(root, table) is not { } node || rows.Count == 0)
        {
            return null;
        }

        if (node.Kind == "tree")
        {
            var items = Items(node.Children).ToList();
            return rows.Any(r => r < 0 || r >= items.Count)
                ? null
                : ([.. rows.Select(r => items[r].Id ?? r.ToString(System.Globalization.CultureInfo.InvariantCulture))], items[rows[0]].Context);
        }

        if (rows.Any(r => r < 0 || r >= (node.Rows?.Length ?? 0)))
        {
            return null;
        }

        var ids = rows.Select(r => node.RowIds is { } rowIds && r < rowIds.Length ? rowIds[r] : r.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var context = node.RowContexts is { } contexts && rows[0] < contexts.Length ? contexts[rows[0]] : null;
        return (ids, context);
    }

    /// <summary>
    /// The visible entries of a row's menu (tests): <paramref name="view"/> is what when-clauses see (a tool window's id, a
    /// custom editor's view type), <paramref name="viewId"/> the view the rows are in.
    /// </summary>
    internal IReadOnlyList<Workbench.Menus.MenuItem> PluginViewRowMenuItems(string view, string viewId, string table, IReadOnlyList<int> rows) =>
        PluginViewRows(Plugins.GetView(viewId), table, rows) is var (_, context)
            ? Workbench.Menus.GetItems(MenuLocations.ViewRow, PluginViewRowScope(view, table, context))
            : [];

    /// <summary>A row's menu from <c>view/row</c>; null when no entry applies.</summary>
    internal ContextMenu? PluginViewRowMenu(string view, string viewId, string table, IReadOnlyList<int> rows)
    {
        if (PluginViewRows(Plugins.GetView(viewId), table, rows) is not var (ids, context))
        {
            return null;
        }

        var scope = PluginViewRowScope(view, table, context);
        var args = PluginViewRowArguments(viewId, table, ids);
        return MenuBuilder.Context(this, MenuLocations.ViewRow, new MenuBuilder.MenuShape(c => new RelayCommand(() => _ = RunAsync(c, args, scope)))
        {
            Scope = scope,
        });
    }
}
