using Avalonia.Controls;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Views;

/// <summary>
/// What the debugger's variable trees (Locals, Autos, Watch, QuickWatch) can do with a value, set by the shell: it owns
/// the Watch window, QuickWatch and the visualizers (ADR 0021).
/// </summary>
public static class VariableActions
{
    public static Func<string, Task>? AddWatch { get; set; }

    public static Func<string, Task>? QuickWatch { get; set; }

    public static Func<VariableNode, VisualizerKind, Task>? Visualize { get; set; }

    /// <summary>The plugins' visualizers for a type: id and title (proposed API 0.2.7).</summary>
    public static Func<string?, IReadOnlyList<(string Id, string Title)>>? PluginVisualizers { get; set; }

    public static Func<VariableNode, string, Task>? VisualizeWithPlugin { get; set; }

    public static Func<string, Task>? CopyText { get; set; }

    /// <summary>Ask AI About the Value (M51), offered while AI assistance is on (<see cref="CanAskAi"/>).</summary>
    public static Func<VariableNode, Task>? AskAi { get; set; }

    public static Func<bool>? CanAskAi { get; set; }

    /// <summary>Make Object ID (M58), offered while the debugger gives objects IDs (<see cref="CanMakeObjectId"/>): the expression's object.</summary>
    public static Func<string, Task>? MakeObjectId { get; set; }

    public static Func<bool>? CanMakeObjectId { get; set; }

    /// <summary>Delete Object ID: the ID's name (<c>$1</c>).</summary>
    public static Func<string, Task>? DeleteObjectId { get; set; }
}

/// <summary>The menu and visualizers of a value in the data tip and the variable windows.</summary>
internal static class VariableTreeSupport
{
    /// <summary>A visualizer a value can be opened in: its title, whether a plugin gives it, and what opens it.</summary>
    public sealed record VisualizerChoice(string Title, bool IsPlugin, Action Open);

    /// <summary>Whether <see cref="VisualizerChoices"/> has any, without making them (a data tip asks it of each of its members).</summary>
    public static bool HasVisualizers(VariableNode node) =>
        !node.IsError && !node.IsPlaceholder
        && (node.IsString || (node.EvaluateName is not null && (Visualizers.ForType(node.Type).Count > 0 || VariableActions.PluginVisualizers?.Invoke(node.Type) is { Count: > 0 })));

    /// <summary>
    /// The visualizers <paramref name="node"/> can be opened in, the likely one first: Text, JSON, XML and HTML for a
    /// string, Grid (and Image) for a collection, then the plugins' for its type.
    /// </summary>
    public static IReadOnlyList<VisualizerChoice> VisualizerChoices(VariableNode node)
    {
        if (node.IsError || node.IsPlaceholder)
        {
            return [];
        }

        var kinds = node.IsString ? Visualizers.Suggested(ViewModels.Visualizers.Unquote(node.Value))
            : node.EvaluateName is not null ? Visualizers.ForType(node.Type)
            : [];
        var plugins = node.EvaluateName is not null ? VariableActions.PluginVisualizers?.Invoke(node.Type) ?? [] : [];
        return [
            .. kinds.Select(kind => new VisualizerChoice(Visualizers.Title(kind), false, () => _ = VariableActions.Visualize?.Invoke(node, kind))),
            .. plugins.Select(p => new VisualizerChoice(p.Title, true, () => _ = VariableActions.VisualizeWithPlugin?.Invoke(node, p.Id))),
        ];
    }

    /// <summary>
    /// A value's menu: Edit Value (with <paramref name="edit"/>, for a value that can change), copying, Add Watch,
    /// QuickWatch, Pin to Source (with <paramref name="pin"/>), the visualizers, and Ask AI About the Value while AI is on.
    /// </summary>
    public static List<Control> MenuItems(VariableNode node, Action? edit, Action? pin = null)
    {
        var items = new List<Control>();
        if (edit is not null)
        {
            items.Add(Item(Localizer.Get("msg.variableTree.editValue", "Edit Value"), "edit", edit, "F2"));
        }

        items.Add(Item(Localizer.Get("msg.variableTree.copyValue", "Copy Value"), "copy", () => _ = VariableActions.CopyText?.Invoke(node.Value)));
        if (node.EvaluateName is { } expression)
        {
            items.Add(Item(Localizer.Get("msg.variableTree.copyExpression", "Copy Expression"), "copy", () => _ = VariableActions.CopyText?.Invoke(expression)));
            items.Add(new Separator());
            items.Add(Item(Localizer.Get("msg.variableTree.addWatch", "Add Watch"), "watch", () => _ = VariableActions.AddWatch?.Invoke(expression)));
            items.Add(Item(Localizer.Get("msg.variableTree.quickWatch", "QuickWatch"), "watch", () => _ = VariableActions.QuickWatch?.Invoke(expression), "Shift+F9"));
            if (pin is not null)
            {
                items.Add(Item(Localizer.Get("msg.variableTree.pinToSource", "Pin to Source"), "pin", pin));
            }

            if (!node.IsError && !node.IsPlaceholder && VariableActions.CanMakeObjectId?.Invoke() == true)
            {
                // An object that has an ID says so after its value: {$1}.
                items.Add(ObjectIdOf(node.Value) is { } id
                    ? Item(Localizer.Get("msg.variableTree.deleteObjectId", "Delete Object ID"), "cancel", () => _ = VariableActions.DeleteObjectId?.Invoke(id))
                    : Item(Localizer.Get("msg.variableTree.makeObjectId", "Make Object ID"), "tag", () => _ = VariableActions.MakeObjectId?.Invoke(expression)));
            }
        }

        var visualizers = VisualizerChoices(node);
        if (visualizers.Count > 0)
        {
            items.Add(new Separator());
            items.Add(Controls.MenuEntry.Submenu(Localizer.Get("msg.variableTree.view", "View"), "window", visualizers.Select(v => Item(v.Title, null, v.Open))));
        }

        if (!node.IsPlaceholder && VariableActions.CanAskAi?.Invoke() == true)
        {
            items.Add(new Separator());
            items.Add(Item(Localizer.Get("msg.variableTree.askAiAboutTheValue", "Ask AI About the Value"), "sparkle", () => _ = VariableActions.AskAi?.Invoke(node)));
        }

        return items;
    }

    /// <summary>The ID the debugger wrote after an object's value (<c>{Type} {$1}</c>), or null.</summary>
    internal static string? ObjectIdOf(string? value)
    {
        if (value is null || !value.EndsWith('}') || value.LastIndexOf(" {$", StringComparison.Ordinal) is not (var open and >= 0))
        {
            return null;
        }

        var id = value[(open + 2)..^1];
        return id.Length > 1 && id.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0 ? id : null;
    }

    private static MenuItem Item(string header, string? icon, Action action, string? keys = null) => Controls.MenuEntry.Create(header, icon, keys: keys, click: action);
}
