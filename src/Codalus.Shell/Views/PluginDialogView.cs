using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Plugins;

namespace Codalus.Shell.Views;

/// <summary>
/// Plugins' dialogs (plugin API 1.6.0), each over the one before it with its own scrim, in the frame of the IDE's dialogs
/// (<see cref="DialogView"/>). The top one takes the keyboard; when it closes, the focus goes back to where it was in the
/// one under it.
/// </summary>
public sealed class PluginDialogStackView : Panel
{
    private readonly Dictionary<PluginDialogViewModel, (Panel Layer, IInputElement? FocusBefore)> _layers = [];
    private PluginDialogsViewModel? _dialogs;
    private PluginManager? _plugins;

    /// <summary>The plugins whose views the dialogs show (their updates come by the dialog's id).</summary>
    public PluginManager? Plugins
    {
        get => _plugins;
        set
        {
            if (_plugins is not null)
            {
                _plugins.ViewChanged -= OnViewChanged;
            }

            _plugins = value;
            if (_plugins is not null)
            {
                _plugins.ViewChanged += OnViewChanged;
            }
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_dialogs is not null)
        {
            _dialogs.Open.CollectionChanged -= OnOpenChanged;
        }

        foreach (var layer in _layers.Values)
        {
            Children.Remove(layer.Layer);
        }

        _layers.Clear();
        _dialogs = DataContext as PluginDialogsViewModel;
        if (_dialogs is not null)
        {
            _dialogs.Open.CollectionChanged += OnOpenChanged;
            // The first dialog opens before this view is made (it's made when one opens): the top one takes the focus.
            foreach (var dialog in _dialogs.Open)
            {
                Add(dialog, focus: dialog == _dialogs.Top);
            }
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Plugins = null;
    }

    /// <summary>A dialog's content changed: the plugin set its view again (by the dialog's id).</summary>
    private void OnViewChanged(object? sender, string viewId) => Ui.Post(() =>
    {
        if (_plugins is { } plugins && _dialogs?.Open.FirstOrDefault(d => !d.IsMessage && d.DialogId == viewId) is { } dialog && plugins.GetView(viewId) is { } root)
        {
            dialog.Root = root;
        }
    });

    private void OnOpenChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var removed in e.OldItems?.OfType<PluginDialogViewModel>() ?? [])
        {
            if (_layers.Remove(removed, out var layer))
            {
                Children.Remove(layer.Layer);
                if (layer.FocusBefore is Visual { IsEffectivelyVisible: true } before && this.IsVisualAncestorOf(before))
                {
                    layer.FocusBefore.Focus();
                }
            }
        }

        foreach (var added in e.NewItems?.OfType<PluginDialogViewModel>() ?? [])
        {
            Add(added, focus: true);
        }
    }

    private void Add(PluginDialogViewModel dialog, bool focus)
    {
        var view = new PluginDialogView(dialog, _plugins) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var layer = new Panel { Children = { view } };
        layer.Bind(BackgroundProperty, layer.GetResourceObservable("Shell.Dialog.Scrim"));
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        _layers[dialog] = (layer, focused is Visual v && this.IsVisualAncestorOf(v) ? focused : null);
        Children.Add(layer);
        if (focus)
        {
            Dispatcher.UIThread.Post(view.FocusFirst, DispatcherPriority.Loaded);
        }
    }
}

/// <summary>
/// One plugin dialog: a header with the title, the plugin's name and a close button (Escape); the plugin's content, which
/// scrolls; and the buttons in the OS's order. Enter presses the default button, except on a button or in a text box that
/// takes several lines.
/// </summary>
public sealed class PluginDialogView : UserControl
{
    private const double DialogWidth = 520;
    private const double MessageWidth = 440;
    private const double WindowMargin = 32;

    private readonly PluginDialogViewModel _dialog;
    private readonly Border _frame;
    private readonly DeclarativeView _content = new() { ContentPadding = new Thickness(20, 8, 20, 16), EmptyText = string.Empty };

    public PluginDialogView(PluginDialogViewModel dialog, PluginManager? plugins)
    {
        _dialog = dialog;
        DataContext = dialog;
        _content.Root = dialog.Root;
        dialog.Typed = () => _content.Typed;
        _content.Raised += (id, kind, value, row) =>
        {
            dialog.OnRaised(id, kind, value, row);
            if (!dialog.IsMessage && plugins is not null)
            {
                _ = plugins.SendViewEventAsync(new Codalus.Plugins.Protocol.ViewEventParams(dialog.DialogId, id, kind, value, row), CancellationToken.None);
            }
        };
        dialog.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PluginDialogViewModel.Root))
            {
                _content.Root = dialog.Root;
            }
        };

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(20, 16, 12, 4) };
        if (dialog.Icon is { } icon)
        {
            var tile = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Top,
                Child = new Icon { Kind = icon, Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            tile.Bind(Border.BackgroundProperty, tile.GetResourceObservable(icon switch
            {
                "warning" => "Shell.Status.Warning",
                "error" => "Shell.Status.Error",
                _ => "Shell.Status.Info",
            }));
            header.Children.Add(tile);
        }

        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(new TextBlock { Text = dialog.Title, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Classes = { "subheading" } });
        if (dialog.HasContext)
        {
            titles.Children.Add(new TextBlock { Text = dialog.Context, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis, Classes = { "muted", "small" } });
        }

        Grid.SetColumn(titles, 1);
        header.Children.Add(titles);
        var close = new Button
        {
            Classes = { "subtle", "icon", "compact" },
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8, 0, 0, 0),
            IsTabStop = false,
            Command = dialog.CancelCommand,
            Content = new Icon { Kind = "close", Width = 16, Height = 16 },
        };
        ToolTip.SetTip(close, Localizer.Get("dialog.closeTip", "Close (Esc)"));
        Avalonia.Automation.AutomationProperties.SetName(close, Localizer.Get("dialog.close", "Close"));
        Grid.SetColumn(close, 2);
        header.Children.Add(close);
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < dialog.Buttons.Count; i++)
        {
            var model = dialog.Buttons[i];
            var button = new Button { Content = model.Label, Command = model.Command, Classes = { "dialog" } };
            if (model.IsDefault)
            {
                button.Classes.Add("accent");
            }

            Avalonia.Automation.AutomationProperties.SetAutomationId(button, "dialogButton_" + dialog.ButtonIds[i]);
            buttons.Children.Add(button);
        }

        var footer = new Border { Classes = { "dialogFooter" }, Child = buttons };
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);

        _frame = new Border
        {
            Classes = { "overlay" },
            Padding = default,
            ClipToBounds = true,
            Child = new DockPanel { Children = { header, footer, _content } },
        };
        _frame.Bind(Border.CornerRadiusProperty, _frame.GetResourceObservable("Shell.CornerRadius.Dialog"));
        KeyboardNavigation.SetTabNavigation(_frame, KeyboardNavigationMode.Cycle);
        Avalonia.Automation.AutomationProperties.SetName(_frame, dialog.Title);
        Content = _frame;
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The plugin's width, or the IDE's (a question narrower); never wider than the window leaves, nor taller.
        var wanted = _dialog.Width ?? (_dialog.IsMessage ? MessageWidth : DialogWidth);
        var room = double.IsFinite(availableSize.Width) ? Math.Max(0, availableSize.Width - WindowMargin) : wanted;
        Set(WidthProperty, Math.Min(wanted, room));
        Set(MaxHeightProperty, double.IsFinite(availableSize.Height) ? Math.Max(0, availableSize.Height - WindowMargin) : double.PositiveInfinity);
        return base.MeasureOverride(availableSize);
    }

    private void Set(StyledProperty<double> property, double value)
    {
        if (!_frame.GetValue(property).Equals(value))
        {
            _frame.SetValue(property, value);
        }
    }

    /// <summary>The first element that takes input (a text box, a check box, a list…), else the default button.</summary>
    internal void FocusFirst()
    {
        var first = _content.GetVisualDescendants().OfType<InputElement>()
            .FirstOrDefault(e => e is TextBox or CheckBox or ComboBox or TreeView or ListBox && e.IsEffectivelyEnabled && e.IsEffectivelyVisible);
        if (first is TextBox box)
        {
            box.Focus(NavigationMethod.Tab);
            box.SelectAll();
        }
        else if (first is not null)
        {
            first.Focus(NavigationMethod.Tab);
        }
        else
        {
            _frame.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("accent"))?.Focus(NavigationMethod.Tab);
        }
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when e.Source is not ComboBox { IsDropDownOpen: true }:
                _dialog.Cancel();
                e.Handled = true;
                break;
            case Key.Enter when e.KeyModifiers == KeyModifiers.None && e.Source is not Button and not TextBox { AcceptsReturn: true } and not ComboBox { IsDropDownOpen: true }:
                _dialog.Accept();
                e.Handled = true;
                break;
        }
    }
}
