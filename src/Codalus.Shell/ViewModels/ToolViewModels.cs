using System.Collections.ObjectModel;
using System.Text.Json;
using System.Windows.Input;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Output;
using Codalus.Workbench.Plugins;

namespace Codalus.Shell.ViewModels;

/// <summary>The Output tool window: one channel at a time, with clear and scroll lock.</summary>
public sealed class OutputViewModel : ObservableObject
{
    private OutputChannel? _selected;
    private bool _scrollLock;
    private bool _wordWrap;

    public OutputViewModel(OutputService output, EditorFont font)
    {
        Font = font;
        foreach (var channel in output.Channels)
        {
            Channels.Add(channel);
        }

        output.ChannelAdded += (_, channel) => Ui.Post(() =>
        {
            if (!Channels.Contains(channel))
            {
                Channels.Add(channel);
            }

            Selected ??= channel;
        });
        _selected = Channels.FirstOrDefault();
        ClearCommand = new RelayCommand(() => Selected?.Clear());
    }

    public EditorFont Font { get; }

    public ObservableCollection<OutputChannel> Channels { get; } = [];

    public OutputChannel? Selected
    {
        get => _selected;
        set => SetField(ref _selected, value);
    }

    public bool ScrollLock
    {
        get => _scrollLock;
        set => SetField(ref _scrollLock, value);
    }

    public bool WordWrap
    {
        get => _wordWrap;
        set => SetField(ref _wordWrap, value);
    }

    public ICommand ClearCommand { get; }
}

public sealed class PluginRowViewModel(PluginDescription plugin, bool turnedOff, Action<string, bool>? setTurnedOff, long? hostMemory = null, PluginRowActions? actions = null)
{
    public string Name => plugin.DisplayName;

    public string Id => plugin.Id;

    public string Version => plugin.Manifest?.Version ?? "?";

    public PluginDescription Plugin => plugin;

    public bool IsBuiltIn => plugin.IsBuiltIn;

    public string? Publisher => plugin.Manifest?.Publisher;

    public string? Description => plugin.Manifest?.Description;

    /// <summary>Turned off in the settings (it may still run until the next start).</summary>
    public bool TurnedOff => turnedOff;

    /// <summary>Its gallery change that waits for the next start.</summary>
    public PluginPendingChange Pending => actions?.Pending?.Invoke(plugin.Id) ?? PluginPendingChange.None;

    /// <summary>Turned off now, still running until the next start.</summary>
    public bool TurnsOffAtRestart => turnedOff && plugin.State != PluginState.Disabled;

    /// <summary>Turned back on now, still not loaded until the next start.</summary>
    public bool TurnsOnAtRestart => !turnedOff && plugin.State == PluginState.Disabled;

    /// <summary>
    /// The state, and what changes at the next start: the user turned the plugin off or on (M23b), or uninstalled or
    /// updated it from the gallery.
    /// </summary>
    public string State => actions?.Pending?.Invoke(plugin.Id) switch
    {
        PluginPendingChange.Uninstall => Localizer.Format("msg.toolViews.pluginUninstalledAtNextStart", "{0}, uninstalled at the next start", plugin.State),
        PluginPendingChange.Update => Localizer.Format("msg.toolViews.pluginUpdatedAtNextStart", "{0}, updated at the next start", plugin.State),
        _ => turnedOff == (plugin.State == PluginState.Disabled)
            ? plugin.State.ToString()
            : turnedOff
                ? Localizer.Format("msg.toolViews.pluginTurnedOffFromNextStart", "{0}, turned off from the next start", plugin.State)
                : Localizer.Format("msg.toolViews.pluginTurnedOnFromNextStart", "{0}, turned on from the next start", plugin.State),
    };

    /// <summary>Installed from a gallery and not already on its way out: it can be uninstalled (at the next start).</summary>
    public bool CanUninstall => actions?.CanUninstall?.Invoke(plugin.Id) == true && actions.Pending?.Invoke(plugin.Id) != PluginPendingChange.Uninstall;

    public ICommand UninstallCommand => new RelayCommand(_ => actions?.Uninstall?.Invoke(plugin.Id));

    public string ToggleTitle => turnedOff ? Localizer.Get("msg.toolViews.turnOn", "Turn On") : Localizer.Get("msg.toolViews.turnOff", "Turn Off");

    public bool CanToggle => setTurnedOff is not null && plugin.State is not (PluginState.Invalid or PluginState.Incompatible);

    public ICommand ToggleCommand => new RelayCommand(_ => setTurnedOff?.Invoke(plugin.Id, !turnedOff));

    public string? Error => plugin.Error;

    public bool HasError => !string.IsNullOrEmpty(plugin.Error) && plugin.State is PluginState.Failed or PluginState.Invalid or PluginState.Incompatible;

    public string Details => plugin.IsBuiltIn
        ? Localizer.Format("msg.toolViews.pluginDetailsBuiltIn", "{0} {1} · built-in · {2} host{3}", plugin.Id, Version, plugin.HostGroup, Performance)
        : Localizer.Format("msg.toolViews.pluginDetailsInstalled", "{0} {1} · installed · {2} host{3}", plugin.Id, Version, plugin.HostGroup, Performance);

    /// <summary>
    /// Where its time and memory go (M22d): the activation, its commands this session, and its host's memory (shared
    /// by the plugins in that host).
    /// </summary>
    public string Performance
    {
        get
        {
            var parts = new List<string>();
            if (plugin.ActivationTime is { } activation)
            {
                parts.Add(Localizer.Format("msg.toolViews.pluginActivatedIn", "activated in {0}", Milliseconds(activation)));
            }

            if (plugin.Commands is { Calls: > 0 } commands)
            {
                parts.Add(commands.Calls == 1
                    ? Localizer.Format("msg.toolViews.pluginOneCommandSlowest", "{0} command, slowest {1}", commands.Calls, Milliseconds(commands.Slowest))
                    : Localizer.Format("msg.toolViews.pluginCommandsSlowest", "{0} commands, slowest {1}", commands.Calls, Milliseconds(commands.Slowest)));
            }

            if (hostMemory is { } bytes)
            {
                parts.Add(Localizer.Format("msg.toolViews.pluginHostMemory", "host {0} MB", bytes / (1024 * 1024)));
            }

            return parts.Count == 0 ? string.Empty : " · " + string.Join(" · ", parts);
        }
    }

    private static string Milliseconds(TimeSpan time) => time.TotalSeconds >= 1 ? $"{time.TotalSeconds:0.0} s" : $"{time.TotalMilliseconds:0} ms";

    public string AccessibleName => $"{Name}, {State}";
}

/// <summary>A change to a plugin that waits for the next start (the gallery's, ADR 0060).</summary>
public enum PluginPendingChange
{
    None,
    Uninstall,
    Update,
}

/// <summary>What an installed plugin's row can do besides turning it off: the gallery's uninstall, and its waiting change.</summary>
public sealed record PluginRowActions(Func<string, bool>? CanUninstall, Action<string>? Uninstall, Func<string, PluginPendingChange>? Pending);

/// <summary>The Plugins page's Installed tab: installed plugins, their state and why a plugin was not loaded.</summary>
public sealed class PluginsViewModel : ObservableObject
{
    private readonly PluginManager _manager;
    private readonly Action<string, bool>? _setTurnedOff;
    private readonly PluginRowActions? _actions;

    public PluginsViewModel(PluginManager manager, Action<string, bool>? setTurnedOff = null, PluginRowActions? actions = null)
    {
        _manager = manager;
        _setTurnedOff = setTurnedOff;
        _actions = actions;
        manager.PluginsChanged += (_, _) => Ui.Post(Refresh);
        Refresh();
    }

    public ObservableCollection<PluginRowViewModel> Plugins { get; } = [];

    public bool IsEmpty => Plugins.Count == 0;

    /// <summary>The list was rebuilt (the Plugins page rebuilds its own from it).</summary>
    public event EventHandler? Refreshed;

    public void Refresh()
    {
        Plugins.Clear();
        foreach (var plugin in _manager.Plugins.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            Plugins.Add(new PluginRowViewModel(plugin, _manager.IsTurnedOff(plugin.Id), _setTurnedOff, plugin.State == PluginState.Active ? _manager.HostMemory(plugin.HostGroup) : null, _actions));
        }

        OnPropertyChanged(nameof(IsEmpty));
        Refreshed?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>A toolbar button of a tool window (contributed to <c>toolWindow/title</c>).</summary>
public sealed class ToolbarActionViewModel(string title, string? keyLabel, ICommand command, string? icon = null)
{
    public string Title { get; } = title;

    /// <summary>The command's icon (<see cref="Controls.CommandIcons"/>): with one, the toolbar shows an icon button (M34h).</summary>
    public string? Icon { get; } = icon;

    public string Tooltip { get; } = keyLabel is null ? title : $"{title} ({keyLabel})";

    public ICommand Command { get; } = command;
}

/// <summary>A plugin-provided tree view (ADR 0003). Children load lazily from the plugin host.</summary>
public sealed class TreeToolViewModel : ObservableObject
{
    private readonly PluginManager _plugins;
    private readonly Action<string, IReadOnlyList<JsonElement>> _run;
    private readonly Dictionary<string, TreeNodeViewModel> _byHandle = new(StringComparer.Ordinal);
    private readonly Func<IReadOnlyList<ToolbarActionViewModel>> _actions;
    private IReadOnlyList<ToolbarActionViewModel> _currentActions = [];
    private int _generation;
    private bool _loaded;
    private string? _message;

    public TreeToolViewModel(string viewId, PluginManager plugins, Action<string, IReadOnlyList<JsonElement>> run, Func<IReadOnlyList<ToolbarActionViewModel>> actions)
    {
        ViewId = viewId;
        _plugins = plugins;
        _run = run;
        _actions = actions;
        plugins.TreeViewRefreshed += (_, e) =>
        {
            if (e.ViewId == viewId)
            {
                Ui.Post(() => Refresh(e.Handle));
            }
        };
    }

    public string ViewId { get; }

    /// <summary>Title bar commands (<c>toolWindow/title</c>), re-evaluated by <see cref="RefreshActions"/>.</summary>
    public IReadOnlyList<ToolbarActionViewModel> Actions
    {
        get => _currentActions;
        private set
        {
            if (SetField(ref _currentActions, value))
            {
                OnPropertyChanged(nameof(HasActions));
            }
        }
    }

    public bool HasActions => _currentActions.Count > 0;

    public void RefreshActions() => Actions = _actions();

    public ObservableCollection<TreeNodeViewModel> Roots { get; } = [];

    /// <summary>Shown instead of the tree while loading, when empty or when the plugin failed.</summary>
    public string? Message
    {
        get => _message;
        private set
        {
            if (SetField(ref _message, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => _message is not null;

    /// <summary>Called when the view appears; loads the roots once.</summary>
    public void EnsureLoaded()
    {
        if (!_loaded)
        {
            _loaded = true;
            _ = LoadRootsAsync();
        }
    }

    public void Activate(TreeNodeViewModel node)
    {
        if (node.Item?.Command is { } command)
        {
            _run(command.Id, command.Args ?? []);
        }
    }

    internal async Task LoadChildrenAsync(TreeNodeViewModel node)
    {
        var generation = _generation;
        var children = await FetchAsync(node.Item!.Handle).ConfigureAwait(true);
        if (generation == _generation)
        {
            node.SetChildren((children ?? []).Select(Create));
        }
    }

    internal void Refresh(string? handle)
    {
        if (handle is not null && _byHandle.TryGetValue(handle, out var node))
        {
            if (node.IsExpanded)
            {
                _ = LoadChildrenAsync(node);
            }
            else
            {
                node.ResetChildren();
            }

            return;
        }

        if (_loaded)
        {
            _ = LoadRootsAsync();
        }
    }

    private async Task LoadRootsAsync()
    {
        var generation = ++_generation;
        if (Roots.Count == 0)
        {
            Message = Localizer.Get("msg.toolViews.loading", "Loading…");
        }

        var roots = await FetchAsync(null).ConfigureAwait(true);
        if (generation != _generation)
        {
            return;
        }

        if (roots is null)
        {
            // A refresh that failed keeps the tree it had, under the failure (FetchAsync's message): a plugin that didn't
            // answer in time emptied the Start page, and "Nothing to show." replaced the reason.
            return;
        }

        _byHandle.Clear();
        Roots.Clear();
        foreach (var root in roots)
        {
            Roots.Add(Create(root));
        }

        if (Roots.Count > 0)
        {
            Message = null;
        }
        else if (_plugins.Plugins.FirstOrDefault(p => p.ActivationEvents.Contains("onView:" + ViewId)) is { State: PluginState.Failed or PluginState.Invalid or PluginState.Incompatible } owner)
        {
            Message = Localizer.Format("msg.toolViews.pluginIsNotAvailable", "{0} is not available: {1}", owner.DisplayName, owner.Error);
        }
        else
        {
            Message = Localizer.Get("msg.toolViews.nothingToShow", "Nothing to show.");
        }
    }

    /// <summary>The plugin's items, or null when it failed (and <see cref="Message"/> says why).</summary>
    private async Task<IReadOnlyList<TreeItemDto>?> FetchAsync(string? handle)
    {
        try
        {
            return await _plugins.GetTreeChildrenAsync(ViewId, handle, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Message = Localizer.Format("msg.toolViews.couldNotLoadThisView", "Could not load this view: {0}", ex.Message);
            return null;
        }
        catch (OperationCanceledException)
        {
            Message = Localizer.Get("msg.toolViews.thePluginDidNotRespondInTime", "The plugin did not respond in time.");
            return null;
        }
    }

    private TreeNodeViewModel Create(TreeItemDto item)
    {
        var node = new TreeNodeViewModel(this, item);
        _byHandle[item.Handle] = node;
        return node;
    }
}

public sealed class TreeNodeViewModel : ObservableObject
{
    private readonly TreeToolViewModel? _owner;
    private bool _isExpanded;
    private bool _childrenLoaded;

    internal TreeNodeViewModel(TreeToolViewModel? owner, TreeItemDto? item, string? placeholder = null)
    {
        _owner = owner;
        Item = item;
        Label = item?.Label ?? placeholder ?? string.Empty;
        if (item is { Collapsible: "collapsed" or "expanded" })
        {
            Children.Add(Placeholder());
            if (item.Collapsible == "expanded")
            {
                IsExpanded = true;
            }
        }
    }

    public TreeItemDto? Item { get; }

    public string Label { get; }

    public string? Description => Item?.Description;

    public bool HasDescription => !string.IsNullOrEmpty(Item?.Description);

    public string? Tooltip => Item?.Tooltip ?? Item?.Label;

    public string? Icon => Item?.Icon;

    public bool HasIcon => Item?.Icon is not null;

    public bool IsPlaceholder => Item is null;

    public string AccessibleName => HasDescription ? $"{Label}, {Description}" : Label;

    public ObservableCollection<TreeNodeViewModel> Children { get; } = [];

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetField(ref _isExpanded, value) && value && !_childrenLoaded && _owner is not null && Item is not null)
            {
                _childrenLoaded = true;
                _ = _owner.LoadChildrenAsync(this);
            }
        }
    }

    internal void SetChildren(IEnumerable<TreeNodeViewModel> children)
    {
        _childrenLoaded = true;
        Children.Clear();
        foreach (var child in children)
        {
            Children.Add(child);
        }
    }

    internal void ResetChildren()
    {
        _childrenLoaded = false;
        Children.Clear();
        Children.Add(Placeholder());
    }

    private static TreeNodeViewModel Placeholder() => new(null, null, Localizer.Get("msg.toolViews.loading", "Loading…"));
}

/// <summary>A plugin-provided Markdown view (ADR 0003).</summary>
public sealed class MarkdownToolViewModel : ObservableObject
{
    private readonly PluginManager _plugins;
    private string _markdown;
    private bool _activated;

    public MarkdownToolViewModel(string viewId, PluginManager plugins, Action<string, IReadOnlyList<JsonElement>> run)
    {
        ViewId = viewId;
        _plugins = plugins;
        Run = run;
        _markdown = plugins.GetMarkdown(viewId) ?? string.Empty;
        plugins.MarkdownChanged += (_, id) =>
        {
            if (id == viewId)
            {
                Ui.Post(() => Markdown = plugins.GetMarkdown(viewId) ?? string.Empty);
            }
        };
    }

    public string ViewId { get; }

    public Action<string, IReadOnlyList<JsonElement>> Run { get; }

    public string Markdown
    {
        get => _markdown;
        private set => SetField(ref _markdown, value);
    }

    public void EnsureActivated()
    {
        if (!_activated)
        {
            _activated = true;
            _ = _plugins.OnViewOpenedAsync(ViewId, CancellationToken.None);
        }
    }
}
