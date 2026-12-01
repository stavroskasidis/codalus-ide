using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Plugins;

namespace Codalus.Shell;

/// <summary>
/// Plugins' controls on toolbars and the status bar (plugin API 1.5.0, <c>contributes.toolbarItems</c>): buttons, menu
/// buttons, drop-downs, search boxes, check boxes and labels on the standard toolbar, a plugin's own toolbars (drawn after
/// the standard toolbar's buttons) and the status bar. A control runs its command with the user's value (the option, the
/// text, true or false); <c>Window.SetToolbarItem</c> changes it. Each control is built once and updated in place, so a
/// search box keeps its focus and text while its plugin updates it.
/// </summary>
public sealed partial class ShellHost
{
    private readonly Dictionary<string, Control> _pluginControls = new(StringComparer.Ordinal);
    private int _pluginToolbarsPending;

    private void InitializePluginToolbars()
    {
        Workbench.PluginToolbars.Changed += (_, _) => SchedulePluginToolbars();
        Workbench.Context.Changed += (_, _) => SchedulePluginToolbars(); // when-clauses
        SchedulePluginToolbars();
    }

    /// <summary>Updates the controls once for a burst of changes (a context change comes with others).</summary>
    private void SchedulePluginToolbars()
    {
        if (Interlocked.Exchange(ref _pluginToolbarsPending, 1) == 0)
        {
            Ui.Post(() =>
            {
                Volatile.Write(ref _pluginToolbarsPending, 0);
                ApplyPluginToolbars();
            });
        }
    }

    /// <summary>Puts each location's visible controls in its place: the toolbar's groups and the status bar's two ends.</summary>
    internal void ApplyPluginToolbars()
    {
        var registry = Workbench.PluginToolbars;
        List<(string?, IReadOnlyList<Control>)> groups = [(null, Controls(PluginToolbars.StandardToolbar))];
        groups.AddRange(registry.Toolbars.Select(t => ((string?)t.Title, Controls(PluginToolbars.ToolbarPrefix + t.Id))));
        if (Toolbar is not null && !SameGroups(Toolbar.PluginGroups, groups))
        {
            Toolbar.SetPluginGroups(groups);
        }

        Replace(StatusBar.PluginLeft, Controls(PluginToolbars.StatusBarLeft));
        Replace(StatusBar.PluginRight, Controls(PluginToolbars.StatusBarRight));

        IReadOnlyList<Control> Controls(string location) =>
            [.. registry.GetItems(location, Workbench.Context).Select(item => PluginControl(item, statusBar: location.StartsWith("statusBar/", StringComparison.Ordinal)))];

        static void Replace(System.Collections.ObjectModel.ObservableCollection<Control> target, IReadOnlyList<Control> controls)
        {
            if (!target.SequenceEqual(controls))
            {
                target.Clear();
                foreach (var control in controls)
                {
                    target.Add(control);
                }
            }
        }

        static bool SameGroups(IReadOnlyList<(string? Title, IReadOnlyList<Control> Controls)> a, List<(string?, IReadOnlyList<Control>)> b) =>
            a.Count == b.Count && a.Zip(b).All(p => p.First.Title == p.Second.Item1 && p.First.Controls.SequenceEqual(p.Second.Item2));
    }

    /// <summary>The control of a plugin's item, built once and brought up to date.</summary>
    internal Control PluginControl(PluginToolbarItem item, bool statusBar)
    {
        var key = $"{item.PluginId}/{item.Id}";
        if (!_pluginControls.TryGetValue(key, out var control))
        {
            control = CreatePluginControl(item, statusBar);
            control.Name = "plugin_" + item.Id;
            AutomationProperties.SetAutomationId(control, item.Id);
            _pluginControls[key] = control;
        }

        UpdatePluginControl(control, item);
        return control;
    }

    private Control CreatePluginControl(PluginToolbarItem item, bool statusBar)
    {
        var key = $"{item.PluginId}/{item.Id}";
        PluginToolbarItem Current() => Workbench.PluginToolbars.Find(item.PluginId, item.Id) ?? item;
        switch (item.Kind)
        {
            case "dropdown":
            {
                var box = new ComboBox { MinWidth = 80, VerticalAlignment = VerticalAlignment.Center };
                box.SelectionChanged += (_, _) =>
                {
                    // Only the user's choice runs the command: an update from the plugin sets the box while Tag is the key.
                    if (box.Tag as string != key && box.SelectedItem is string value && value != Current().Value)
                    {
                        Workbench.PluginToolbars.Set(item.PluginId, item.Id, null, value, null, null, null, null);
                        RunPluginControl(Current(), JsonSerializer.SerializeToElement(value, Docking.ShellJsonContext.Default.String));
                    }
                };
                return box;
            }

            case "search":
            {
                var box = new TextBox { MinWidth = 120, VerticalAlignment = VerticalAlignment.Center, Classes = { "toolbarSearch" } };
                box.KeyDown += (_, e) =>
                {
                    if (e.Key is Key.Enter or Key.Escape)
                    {
                        if (e.Key == Key.Escape)
                        {
                            box.Text = string.Empty;
                        }

                        var text = box.Text ?? string.Empty;
                        Workbench.PluginToolbars.Set(item.PluginId, item.Id, null, text, null, null, null, null);
                        RunPluginControl(Current(), JsonSerializer.SerializeToElement(text, Docking.ShellJsonContext.Default.String));
                        e.Handled = true;
                    }
                };
                return box;
            }

            case "checkbox":
            {
                var box = new CheckBox { VerticalAlignment = VerticalAlignment.Center };
                box.IsCheckedChanged += (_, _) =>
                {
                    var isChecked = box.IsChecked == true;
                    if (box.Tag as string != key && isChecked != Current().Checked)
                    {
                        Workbench.PluginToolbars.Set(item.PluginId, item.Id, null, null, null, isChecked, null, null);
                        RunPluginControl(Current(), null, isChecked);
                    }
                };
                return box;
            }

            case "label":
                return new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Avalonia.Thickness(4, 0) };

            case "menuButton":
            {
                var flyout = new MenuFlyout();
                var button = new DropDownButton { Flyout = flyout, Classes = { statusBar ? "statusbar" : "toolbar" } };
                flyout.Opening += (_, _) =>
                {
                    flyout.Items.Clear();
                    foreach (var command in Current().Items)
                    {
                        var entry = new Avalonia.Controls.MenuItem
                        {
                            Header = Workbench.Commands.Find(command)?.Title ?? command,
                            IsEnabled = Workbench.Commands.IsEnabled(command),
                            Command = new RelayCommand(() => _ = RunAsync(command, [])),
                        };
                        AutomationProperties.SetName(entry, entry.Header?.ToString() ?? command);
                        flyout.Items.Add(entry);
                    }
                };
                return button;
            }

            default: // button
            {
                var button = new Button { Classes = { statusBar ? "statusbar" : "toolbar" } };
                button.Click += (_, _) => RunPluginControl(Current(), null);
                return button;
            }
        }
    }

    /// <summary>Brings a control up to the item's state: its text, value, options, check and whether it's enabled.</summary>
    private static void UpdatePluginControl(Control control, PluginToolbarItem item)
    {
        var key = $"{item.PluginId}/{item.Id}";
        var name = item.Title ?? item.Placeholder ?? item.Tooltip ?? item.Id;
        AutomationProperties.SetName(control, name);
        ToolTip.SetTip(control, item.Tooltip ?? item.Title);
        control.IsEnabled = item.Enabled;
        switch (control)
        {
            case ComboBox box:
                box.Tag = key; // the plugin's update, not the user's choice
                if (!ReferenceEquals(box.ItemsSource, item.Options) && !(box.ItemsSource is IEnumerable<string> shown && shown.SequenceEqual(item.Options)))
                {
                    box.ItemsSource = item.Options.ToList();
                }

                box.SelectedItem = item.Value is { } value && item.Options.Contains(value) ? value : null;
                box.Width = item.Width ?? double.NaN;
                box.Tag = null;
                break;
            case TextBox box:
                box.PlaceholderText = item.Placeholder;
                box.Width = item.Width ?? 160;
                if (!box.IsFocused && box.Text != (item.Value ?? string.Empty))
                {
                    box.Text = item.Value ?? string.Empty; // never under the user's typing
                }

                break;
            case CheckBox box:
                box.Tag = key;
                box.Content = item.Title;
                box.IsChecked = item.Checked;
                box.Tag = null;
                break;
            case TextBlock text:
                text.Text = item.Title ?? string.Empty;
                break;
            case Button button: // and DropDownButton
                button.Content = Content(item);
                break;
        }

        static object Content(PluginToolbarItem item)
        {
            if (item.Icon is not { Length: > 0 } icon)
            {
                return item.Title ?? item.Id;
            }

            var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            panel.Children.Add(new Controls.Icon { Kind = icon, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center });
            if (item.Kind == "menuButton" && item.Title is { Length: > 0 } title)
            {
                panel.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
            }

            return panel;
        }
    }

    /// <summary>Runs a control's command: with its value as the argument, a check box's as a JSON boolean.</summary>
    private void RunPluginControl(PluginToolbarItem item, JsonElement? value, bool? isChecked = null)
    {
        if (item.Command is not { } command)
        {
            return;
        }

        JsonElement[] args = isChecked is { } flag
            ? [JsonElement.Parse(flag ? "true" : "false")]
            : value is { } given ? [given] : [];
        _ = RunAsync(command, args);
    }
}
