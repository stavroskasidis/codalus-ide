using Codalus.Workbench.Context;

namespace Codalus.Workbench.Plugins;

/// <summary>A plugin's own toolbar (plugin API 1.5.0): shown after the standard toolbar's buttons while one of its items is.</summary>
public sealed record PluginToolbar(string Id, string Title, string PluginId);

/// <summary>
/// A plugin's control on a toolbar or the status bar (plugin API 1.5.0): what its manifest declares, and its state at run
/// time (<c>Window.SetToolbarItem</c>).
/// </summary>
/// <param name="Id">The control's id in its plugin.</param>
/// <param name="PluginId">Its plugin.</param>
/// <param name="Location">One of <see cref="PluginToolbars.Locations"/>, or <c>toolbar/&lt;the plugin's toolbar&gt;</c>.</param>
/// <param name="Kind">One of <see cref="PluginToolbars.Kinds"/>.</param>
public sealed record PluginToolbarItem(string Id, string PluginId, string Location, string Kind)
{
    /// <summary>The command it runs: with the chosen option, the search box's text, or true/false as its argument.</summary>
    public string? Command { get; init; }

    public string? Title { get; init; }

    public string? Icon { get; init; }

    public string? Tooltip { get; init; }

    public string? Placeholder { get; init; }

    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>A menu button's commands.</summary>
    public IReadOnlyList<string> Items { get; init; } = [];

    public int? Width { get; init; }

    public WhenClause When { get; init; } = WhenClause.Always;

    public int Order { get; init; }

    /// <summary>A drop-down's chosen option, or a search box's text.</summary>
    public string? Value { get; init; }

    public bool Checked { get; init; }

    public bool Enabled { get; init; } = true;
}

/// <summary>
/// Plugins' toolbars and their controls on toolbars and the status bar (plugin API 1.5.0, from the manifests'
/// <c>contributes.toolbars</c> and <c>contributes.toolbarItems</c>), with their state at run time. The shell draws them.
/// </summary>
public sealed class PluginToolbars
{
    public const string StandardToolbar = "toolbar/standard";
    public const string ToolbarPrefix = "toolbar/";
    public const string StatusBarLeft = "statusBar/left";
    public const string StatusBarRight = "statusBar/right";

    /// <summary>The locations every plugin may use; its own toolbars are <c>toolbar/&lt;id&gt;</c> too.</summary>
    public static IReadOnlyList<string> Locations { get; } = [StandardToolbar, StatusBarLeft, StatusBarRight];

    public static IReadOnlyList<string> Kinds { get; } = ["button", "menuButton", "dropdown", "search", "checkbox", "label"];

    private readonly Lock _lock = new();
    private readonly List<PluginToolbar> _toolbars = [];
    private readonly List<PluginToolbarItem> _items = [];

    /// <summary>A control or a toolbar was added, or a control's state changed.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<PluginToolbar> Toolbars
    {
        get
        {
            lock (_lock)
            {
                return [.. _toolbars];
            }
        }
    }

    public void Add(IEnumerable<PluginToolbar> toolbars, IEnumerable<PluginToolbarItem> items)
    {
        lock (_lock)
        {
            _toolbars.AddRange(toolbars);
            _items.AddRange(items);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A control by its plugin and id; null when there's none.</summary>
    public PluginToolbarItem? Find(string pluginId, string id)
    {
        lock (_lock)
        {
            return _items.FirstOrDefault(i => i.PluginId == pluginId && i.Id == id);
        }
    }

    /// <summary>
    /// Changes a control's state (the nulls keep what it has); false when its plugin declares no such control.
    /// </summary>
    public bool Set(string pluginId, string id, string? text, string? value, IReadOnlyList<string>? options, bool? isChecked, bool? enabled, string? tooltip)
    {
        lock (_lock)
        {
            var index = _items.FindIndex(i => i.PluginId == pluginId && i.Id == id);
            if (index < 0)
            {
                return false;
            }

            var item = _items[index];
            _items[index] = item with
            {
                Title = text ?? item.Title,
                Value = value ?? item.Value,
                Options = options ?? item.Options,
                Checked = isChecked ?? item.Checked,
                Enabled = enabled ?? item.Enabled,
                Tooltip = tooltip ?? item.Tooltip,
            };
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// The controls at <paramref name="location"/> whose when-clause holds, by <c>order</c>, then as their manifests list
    /// them (plugins in the order they loaded).
    /// </summary>
    public IReadOnlyList<PluginToolbarItem> GetItems(string location, IContextKeyReader context)
    {
        List<PluginToolbarItem> items;
        lock (_lock)
        {
            items = [.. _items.Where(i => i.Location == location)];
        }

        return [.. items.Where(i => i.When.Evaluate(context)).OrderBy(i => i.Order)]; // a stable sort
    }
}
