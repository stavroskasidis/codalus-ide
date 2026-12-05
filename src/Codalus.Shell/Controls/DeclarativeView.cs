using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Codalus.Plugins.Protocol;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Controls;

/// <summary>
/// Renders a plugin's declarative view (D2, plugin API 1.0, M22a) with the shell's own controls and theme. Built in code
/// from the element tree (no bindings, so AOT stays clean); an update rebuilds it, keeping what the user typed in a
/// text box whose value the plugin didn't change. What the user does goes to <see cref="Raised"/>.
/// </summary>
public sealed class DeclarativeView : UserControl
{
    private readonly Dictionary<string, string> _typed = new(StringComparer.Ordinal);
    private Dictionary<string, string?> _values = new(StringComparer.Ordinal);
    private ViewNodeDto? _root;

    public DeclarativeView()
    {
        Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    /// <summary>What the user did: element id, kind, value and row (as the plugin API's <c>ViewEvent</c>).</summary>
    public event Action<string, string, string?, int?>? Raised;

    /// <summary>
    /// A table row's menu: the table's id and the selected rows (the row the menu opened on first), selected before. The
    /// shell's own views (the Source Control Providers window) and, since plugin API 1.4.0, plugins' views (<c>view/row</c>).
    /// Null, or a null menu, leaves the row without one.
    /// </summary>
    public Func<string, IReadOnlyList<int>, ContextMenu?>? RowMenu { get; set; }

    /// <summary>The space around the content (a dialog's lines its content up with its title).</summary>
    public Thickness ContentPadding { get; set; } = new(12);

    /// <summary>
    /// What the user typed, checked or picked since the plugin last set each of those values, by element id: a text box's
    /// text, a check box's or a tree item's <c>true</c> or <c>false</c>, a drop-down's option (a dialog's values, plugin API 1.6.0).
    /// </summary>
    public IReadOnlyDictionary<string, string> Typed => _typed;

    /// <summary>The empty state while the plugin hasn't set its view yet.</summary>
    public string EmptyText { get; set; } = Localizer.Get("msg.declarativeView.loading", "Loading…");

    public ViewNodeDto? Root
    {
        get => _root;
        set
        {
            var previous = _values;
            _root = value;
            _values = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (value is not null)
            {
                Collect(value, _values);
            }

            // A value the plugin changed replaces what was typed; one it kept leaves the typing alone.
            foreach (var id in _typed.Keys.ToList())
            {
                if (!_values.TryGetValue(id, out var now) || !previous.TryGetValue(id, out var before) || now != before)
                {
                    _typed.Remove(id);
                }
            }

            ((ScrollViewer)Content!).Content = value is null
                ? new TextBlock { Text = EmptyText, Classes = { "emptyState" } }
                : new Border { Padding = ContentPadding, Child = Build(value) };
        }
    }

    private static void Collect(ViewNodeDto node, Dictionary<string, string?> values)
    {
        if (node.Id is { } id)
        {
            values[id] = node.Checked is { } isChecked && node.Kind is "checkbox" or "item" ? (isChecked ? "true" : "false") : node.Value;
        }

        foreach (var child in node.Children ?? [])
        {
            Collect(child, values);
        }
    }

    private void Raise(string id, string kind, string? value = null, int? row = null) => Raised?.Invoke(id, kind, value, row);

    private Control Build(ViewNodeDto node)
    {
        Control control = node.Kind switch
        {
            "stack" => Stack(node),
            "text" => Text(node),
            "button" => Button(node),
            "textbox" => TextBox(node),
            "checkbox" => CheckBox(node),
            "dropdown" => Dropdown(node),
            "table" => Table(node),
            "tree" => Tree(node),
            "menubutton" => MenuButton(node),
            "toolbar" => Toolbar(node),
            "separator" => new Border { Height = 1, Margin = new Thickness(0, 4), Classes = { "separator" }, Background = Brush("Shell.Border") },
            _ => new TextBlock { Text = $"(unknown element '{node.Kind}')", Classes = { "muted" } },
        };
        control.IsEnabled = !node.Disabled;
        if (node.Id is { } id)
        {
            control.Name = "view_" + id;
            Avalonia.Automation.AutomationProperties.SetAutomationId(control, id);
        }

        return control;
    }

    private static IBrush? Brush(string key) =>
        Application.Current?.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) == true ? value as IBrush : null;

    /// <summary>
    /// Elements one under another, or side by side (a row): a row wraps onto a new line in a narrow pane rather than cut its
    /// last elements off (plugin API 1.5.0), as a toolbar does.
    /// </summary>
    private Panel Stack(ViewNodeDto node)
    {
        if (node.Orientation == "horizontal" && node.Children?.Any(c => c.Kind == "textbox") == true)
        {
            // A text box with a Browse… button beside it (plugin API 1.6.0): the text boxes share the room the rest leave.
            var grid = new Grid();
            var children = node.Children;
            for (var i = 0; i < children.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition(children[i].Kind == "textbox" ? GridLength.Star : GridLength.Auto));
                var built = Build(children[i]);
                built.Margin = new Thickness(0, 0, i == children.Length - 1 ? 0 : 8, 4);
                built.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(built, i);
                grid.Children.Add(built);
            }

            return grid;
        }

        if (node.Orientation == "horizontal")
        {
            var row = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var child in node.Children ?? [])
            {
                var built = Build(child);
                built.Margin = new Thickness(0, 0, 8, 4);
                built.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(built);
            }

            return row;
        }

        var panel = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };
        foreach (var child in node.Children ?? [])
        {
            panel.Children.Add(Build(child));
        }

        return panel;
    }

    private static TextBlock Text(ViewNodeDto node)
    {
        var text = new TextBlock { Text = node.Text ?? string.Empty, TextWrapping = TextWrapping.Wrap };
        switch (node.Style)
        {
            case "heading":
                text.FontSize = 16;
                text.FontWeight = FontWeight.SemiBold;
                break;
            case "muted":
                text.Classes.Add("muted");
                break;
            case "error":
                text.Classes.Add("error"); // plugin API 1.6.0: what's wrong with a dialog's values
                break;
            case "code":
                text.FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace");
                break;
        }

        return text;
    }

    private Button Button(ViewNodeDto node)
    {
        var button = new Button { Content = node.Text ?? node.Id };
        if (node.Style == "primary")
        {
            button.Classes.Add("accent");
        }
        else if (node.Style == "link")
        {
            button.Classes.Add("link"); // plugin API 1.5.0
        }

        button.Click += (_, _) => Raise(node.Id ?? string.Empty, "click");
        return button;
    }

    private TextBox TextBox(ViewNodeDto node)
    {
        var id = node.Id ?? string.Empty;
        var box = new TextBox
        {
            Text = _typed.TryGetValue(id, out var typed) ? typed : node.Value ?? string.Empty,
            PlaceholderText = node.Placeholder,
            MinWidth = 160,
        };
        var multiline = node.Style == "multiline"; // plugin API 1.5.0: a comment box
        if (multiline)
        {
            box.AcceptsReturn = true;
            box.TextWrapping = TextWrapping.Wrap;
            box.MinHeight = 64;
            box.MaxHeight = 200;
        }

        Avalonia.Automation.AutomationProperties.SetName(box, node.Placeholder ?? id);
        var committed = box.Text;
        void Commit()
        {
            if (box.Text != committed)
            {
                committed = box.Text;
                Raise(id, "change", box.Text);
            }
        }

        box.TextChanged += (_, _) => _typed[id] = box.Text ?? string.Empty;
        if (multiline)
        {
            // Before the box takes the key: Enter is a new line, Ctrl+Enter (Cmd+Enter) submits.
            box.AddHandler(InputElement.KeyDownEvent, (_, e) =>
            {
                if (e.Key == Key.Enter && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
                {
                    Commit();
                    Raise(id, "submit", box.Text);
                    e.Handled = true;
                }
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        }
        else
        {
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Commit();
                    e.Handled = true;
                }
            };
        }
        box.LostFocus += (_, _) => Commit();
        return box;
    }

    private CheckBox CheckBox(ViewNodeDto node)
    {
        // A box the user changed stays as they left it when the plugin sets the view again without changing it (API 1.6.0).
        var id = node.Id ?? string.Empty;
        var box = new CheckBox { Content = node.Text, IsChecked = _typed.TryGetValue(id, out var typed) ? typed == "true" : node.Checked == true };
        box.IsCheckedChanged += (_, _) =>
        {
            var value = box.IsChecked == true ? "true" : "false";
            if (id.Length > 0)
            {
                _typed[id] = value;
            }

            Raise(id, "change", value);
        };
        return box;
    }

    private ComboBox Dropdown(ViewNodeDto node)
    {
        var options = node.Options ?? [];
        var id = node.Id ?? string.Empty;
        var shown = _typed.TryGetValue(id, out var typed) ? typed : node.Value;
        var box = new ComboBox { ItemsSource = options, SelectedIndex = shown is { } selected ? Array.IndexOf(options, selected) : -1, MinWidth = 160 };
        Avalonia.Automation.AutomationProperties.SetName(box, node.Id);
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string value && value != shown)
            {
                shown = value;
                if (id.Length > 0)
                {
                    _typed[id] = value;
                }

                Raise(id, "change", value);
            }
        };
        return box;
    }

    /// <summary>A table: a header row, then rows that select on click and activate on double-click or Enter.</summary>
    private StackPanel Table(ViewNodeDto node)
    {
        var columns = node.Columns ?? [];
        var rows = node.Rows ?? [];
        var id = node.Id ?? string.Empty;
        var definitions = string.Join(',', Enumerable.Repeat("*", Math.Max(1, columns.Length)));
        Grid Row(IReadOnlyList<string> cells, bool header)
        {
            var grid = new Grid { ColumnDefinitions = ColumnDefinitions.Parse(definitions) };
            for (var i = 0; i < Math.Max(1, columns.Length); i++)
            {
                var cell = new TextBlock { Text = i < cells.Count ? cells[i] : string.Empty, Margin = new Thickness(6, 3), TextTrimming = TextTrimming.CharacterEllipsis };
                if (cell.Text.Length > 0)
                {
                    // A narrow pane trims cells: the whole text is a hover away (docs/ui-guidelines.md).
                    ToolTip.SetTip(cell, cell.Text);
                }

                if (header)
                {
                    cell.FontWeight = FontWeight.SemiBold;
                }

                Grid.SetColumn(cell, i);
                grid.Children.Add(cell);
            }

            return grid;
        }

        var list = new ListBox
        {
            ItemsSource = rows.Select(r => Row(r, header: false)).ToList(),
            MaxHeight = 480,
            SelectionMode = node.MultiSelect ? SelectionMode.Multiple : SelectionMode.Single,
        };
        // A table's value is its selected row's index (ADR 0113), or a multi-select table's indexes, comma-separated (plugin
        // API 1.4.0): a view drawn again keeps showing what's selected.
        foreach (var part in (node.Value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(node.MultiSelect ? int.MaxValue : 1))
        {
            if (int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var selected) && selected < rows.Length)
            {
                list.Selection.Select(selected);
            }
        }

        Avalonia.Automation.AutomationProperties.SetName(list, id);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex >= 0)
            {
                Raise(id, "select", node.MultiSelect ? string.Join(',', SelectedRows(list)) : null, list.SelectedIndex);
            }
        };
        list.DoubleTapped += (_, _) =>
        {
            if (list.SelectedIndex >= 0)
            {
                Raise(id, "activate", null, list.SelectedIndex);
            }
        };
        list.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && list.SelectedIndex >= 0)
            {
                Raise(id, "activate", null, list.SelectedIndex);
                e.Handled = true;
            }
        };
        list.ContextRequested += (_, e) => OnRowContextRequested(list, id, e);
        var panel = new StackPanel { Spacing = 0 };
        panel.Children.Add(new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush("Shell.Border"), Child = Row(columns, header: true) });
        panel.Children.Add(list);
        return panel;
    }

    /// <summary>
    /// A row's menu (<see cref="RowMenu"/>): the row under the pointer, or from the keyboard (Shift+F10, the Menu key) the
    /// selected one, under it.
    /// </summary>
    private void OnRowContextRequested(ListBox list, string id, ContextRequestedEventArgs e)
    {
        if (RowMenu is not { } rowMenu)
        {
            return;
        }

        var container = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        var index = container is not null ? list.IndexFromContainer(container) : list.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        // A row outside the selection becomes the selection; one in it keeps the others (several files' menu).
        if (!SelectedRows(list).Contains(index))
        {
            list.SelectedIndex = index;
        }

        if (rowMenu(id, [index, .. SelectedRows(list).Where(r => r != index)]) is not { } menu)
        {
            return;
        }

        e.Handled = true;
        if (!e.TryGetPosition(list, out _) && list.ContainerFromIndex(index) is Control row)
        {
            menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
            menu.Open(row);
            return;
        }

        menu.Open(list);
    }

    /// <summary>
    /// A tree (plugin API 1.5.0): items with an icon, a label and a muted description, expanded unless the plugin says not;
    /// several selected with Ctrl and Shift in a multi-select tree. Events carry the items' ids; the row menu
    /// (<see cref="RowMenu"/>) gets the items' positions in the tree's pre-order, as <c>ShellHost.PluginViewRows</c> counts them.
    /// </summary>
    private TreeView Tree(ViewNodeDto node)
    {
        var id = node.Id ?? string.Empty;
        var flat = new List<(ViewNodeDto Item, TreeViewItem Control)>();
        TreeViewItem Item(ViewNodeDto item)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            CheckBox? check = null;
            if (item.Checked is { } isChecked && item.Id is { } itemId)
            {
                // A check box before the item (plugin API 1.6.0): Check Out's files. Space checks the selected items.
                check = new CheckBox
                {
                    IsChecked = _typed.TryGetValue(itemId, out var typed) ? typed == "true" : isChecked,
                    IsEnabled = !item.Disabled,
                    IsTabStop = false,
                    MinWidth = 0,
                    Padding = default,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Avalonia.Automation.AutomationProperties.SetName(check, item.Text ?? itemId);
                check.IsCheckedChanged += (_, _) =>
                {
                    var value = check.IsChecked == true ? "true" : "false";
                    _typed[itemId] = value;
                    Raise(itemId, "change", value);
                };
                header.Children.Add(check);
            }

            if (IconKind(item.Icon) is { } kind)
            {
                header.Children.Add(new Icon { Kind = kind, Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center });
            }

            header.Children.Add(new TextBlock { Text = item.Text ?? string.Empty, VerticalAlignment = VerticalAlignment.Center });
            if (item.Description is { Length: > 0 } description)
            {
                header.Children.Add(new TextBlock { Text = description, Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            }

            var control = new TreeViewItem { Header = header, IsExpanded = item.Expanded ?? true, Tag = check };
            Avalonia.Automation.AutomationProperties.SetName(control, item.Text ?? item.Id ?? string.Empty);
            flat.Add((item, control));
            foreach (var child in item.Children ?? [])
            {
                control.Items.Add(Item(child));
            }

            return control;
        }

        var tree = new TreeView { SelectionMode = node.MultiSelect ? SelectionMode.Multiple : SelectionMode.Single, MaxHeight = 640 };
        foreach (var item in node.Children ?? [])
        {
            tree.Items.Add(Item(item));
        }

        Avalonia.Automation.AutomationProperties.SetName(tree, id);

        // A tree's value is its selected items' ids, one per line: a view drawn again keeps showing what's selected.
        var selected = new HashSet<string>((node.Value ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        foreach (var (item, control) in flat.Where(x => x.Item.Id is { } itemId && selected.Contains(itemId)).Take(node.MultiSelect ? int.MaxValue : 1))
        {
            tree.SelectedItems.Add(control);
        }

        List<int> Selected() => [.. flat.Select((x, i) => (x.Control, i)).Where(x => tree.SelectedItems.Contains(x.Control)).Select(x => x.i)];
        string Ids(IEnumerable<int> rows) => string.Join('\n', rows.Select(r => flat[r].Item.Id ?? r.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        tree.SelectionChanged += (_, _) =>
        {
            if (Selected() is [var first, ..] rows)
            {
                Raise(id, "select", Ids(rows), first);
            }
        };
        void Activate()
        {
            if (Selected() is [var first, ..])
            {
                Raise(id, "activate", Ids([first]), first);
            }
        }

        tree.DoubleTapped += (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<CheckBox>(includeSelf: true) is null)
            {
                Activate();
            }
        };
        tree.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Activate();
                e.Handled = true;
            }
            else if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None
                && flat.Where(x => tree.SelectedItems.Contains(x.Control) && x.Control.Tag is CheckBox { IsEffectivelyEnabled: true }).Select(x => (CheckBox)x.Control.Tag!).ToList() is [var firstBox, ..] boxes)
            {
                // Space checks the selected items, or unchecks them when the first is checked.
                var check = firstBox.IsChecked != true;
                foreach (var box in boxes)
                {
                    box.IsChecked = check;
                }

                e.Handled = true;
            }
        };
        tree.ContextRequested += (_, e) =>
        {
            if (RowMenu is not { } rowMenu)
            {
                return;
            }

            var container = (e.Source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true);
            var index = container is not null ? flat.FindIndex(x => x.Control == container) : Selected().FirstOrDefault(-1);
            if (index < 0)
            {
                return;
            }

            if (!tree.SelectedItems.Contains(flat[index].Control))
            {
                tree.SelectedItems.Clear();
                tree.SelectedItems.Add(flat[index].Control);
            }

            if (rowMenu(id, [index, .. Selected().Where(r => r != index)]) is not { } menu)
            {
                return;
            }

            e.Handled = true;
            if (!e.TryGetPosition(tree, out Point _))
            {
                menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
                menu.Open(flat[index].Control);
                return;
            }

            menu.Open(tree);
        };
        return tree;
    }

    /// <summary>An item's icon: <c>file:&lt;name&gt;</c> and <c>folder:&lt;name&gt;</c> from the icon theme, else a name of the shell's set.</summary>
    internal static string? IconKind(string? icon) => icon switch
    {
        null or "" => null,
        _ when icon.StartsWith("file:", StringComparison.Ordinal) => FileIcons.ForFile(icon["file:".Length..]),
        _ when icon.StartsWith("folder:", StringComparison.Ordinal) => FileIcons.ForFolder(icon["folder:".Length..], open: false),
        _ => icon,
    };

    /// <summary>A button with a menu of its children (plugin API 1.5.0): choosing one raises its click.</summary>
    private DropDownButton MenuButton(ViewNodeDto node)
    {
        var flyout = new MenuFlyout();
        foreach (var child in node.Children ?? [])
        {
            if (child.Kind == "separator")
            {
                flyout.Items.Add(new Separator());
                continue;
            }

            var entry = MenuEntry.Create(child.Text ?? child.Id ?? string.Empty, null, click: () => Raise(child.Id ?? string.Empty, "click"));
            entry.IsEnabled = !child.Disabled;
            flyout.Items.Add(entry);
        }

        var button = new DropDownButton { Content = node.Text ?? node.Id, Flyout = flyout };
        if (node.Style == "link")
        {
            button.Classes.Add("link");
        }

        return button;
    }

    /// <summary>A table's selected rows, in order.</summary>
    private static List<int> SelectedRows(ListBox list) =>
        [.. (list.Selection.SelectedIndexes ?? []).Where(i => i >= 0).Order()];

    /// <summary>A row of buttons that wraps onto a new line in a narrow pane, rather than cutting a button off.</summary>
    private WrapPanel Toolbar(ViewNodeDto node)
    {
        var bar = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var child in node.Children ?? [])
        {
            var built = Build(child);
            if (built is Button button)
            {
                button.Classes.Add("toolbar");
            }

            built.Margin = new Thickness(0, 0, 4, 4);
            bar.Children.Add(built);
        }

        return bar;
    }
}
