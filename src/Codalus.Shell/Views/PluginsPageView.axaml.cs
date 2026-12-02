using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Codalus.Shell.Controls;
using Codalus.Shell.ViewModels;

namespace Codalus.Shell.Views;

/// <summary>
/// The Plugins page (<see cref="PluginsPageViewModel"/>): Enter in the search box searches the gallery (Browse), Down moves
/// into the list; a newly selected plugin's details scroll back to the top.
/// </summary>
public sealed partial class PluginsPageView : UserControl, IPaneView
{
    private PluginsPageViewModel? _viewModel;

    public PluginsPageView()
    {
        InitializeComponent();
        SearchBox.AddHandler(KeyDownEvent, OnSearchKeyDown, RoutingStrategies.Tunnel);
    }

    public void FocusPrimary()
    {
        if (_viewModel is { IsBrowseTab: true } || List.ItemCount == 0)
        {
            SearchBox.Focus();
        }
        else
        {
            List.Focus();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _viewModel = DataContext as PluginsPageViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelChanged;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelChanged;
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PluginsPageViewModel.Details))
        {
            DetailsScroller.Offset = default;
        }
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _viewModel is { IsBrowseTab: true } vm)
        {
            _ = vm.SearchNowAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && List.ItemCount > 0)
        {
            var index = Math.Max(0, List.SelectedIndex);
            while (index < List.ItemCount && List.Items[index] is PluginEntryViewModel { IsHeader: true })
            {
                index++;
            }

            if (index < List.ItemCount)
            {
                List.SelectedIndex = index;
                List.ContainerFromIndex(index)?.Focus();
            }

            e.Handled = true;
        }
    }
}
