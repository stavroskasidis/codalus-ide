using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Plugins;
using Codalus.Workbench.Settings;

namespace Codalus.Shell.ViewModels;

/// <summary>
/// The Plugins page, among the documents, in the shape of the NuGet Package Manager: Browse (the Plugin Gallery: search,
/// install), Installed (the user's plugins, then the built-in ones: turn off or on, uninstall) and Updates (the gallery
/// plugins with newer versions), a list of plugins on the left and the selected one's details on the right. Changes that
/// wait for a restart show in a bar above the list.
/// </summary>
public sealed class PluginsPageViewModel : ObservableObject
{
    public const int BrowseTab = 0;
    public const int InstalledTab = 1;
    public const int UpdatesTab = 2;

    private readonly ShellHost _shell;
    private int _tabIndex = InstalledTab;
    private string _search = string.Empty;
    private PluginEntryViewModel? _selected;
    private PluginDetailsViewModel? _details;
    private bool _isLoading;
    private bool _isBusy;
    private string? _status;
    private bool _browsed;
    private IReadOnlyList<GalleryPlugin> _results = [];
    private IReadOnlyList<PluginUpdate> _updates = [];
    private int _searchGeneration;

    internal PluginsPageViewModel(ShellHost shell, PluginsViewModel installed)
    {
        _shell = shell;
        Installed = installed;
        installed.Refreshed += (_, _) => Rebuild();
        RefreshCommand = new RelayCommand(() => _ = RefreshAsync());
        OpenSettingsCommand = new RelayCommand(() => _shell.OpenSettings("plugins."));
        OpenFolderCommand = new RelayCommand(_shell.OpenPluginsFolder);
        RestartCommand = new RelayCommand(_shell.Restart);
        UpdateAllCommand = new RelayCommand(() => _ = _shell.StagePluginUpdatesAsync(_updates), () => !_isBusy && _updates.Count > 0);
        Rebuild();
    }

    /// <summary>The installed plugins (the shell's list, which the Installed tab shows).</summary>
    public PluginsViewModel Installed { get; }

    public int TabIndex
    {
        get => _tabIndex;
        set
        {
            if (SetField(ref _tabIndex, value))
            {
                OnPropertyChanged(nameof(IsBrowseTab));
                OnPropertyChanged(nameof(IsInstalledTab));
                OnPropertyChanged(nameof(IsUpdatesTab));
                OnPropertyChanged(nameof(SearchPlaceholder));
                Status = null;
                Selected = null;
                Rebuild();
            }

            if (value == BrowseTab && !_browsed)
            {
                _browsed = true;
                _ = SearchNowAsync();
            }
        }
    }

    public bool IsBrowseTab
    {
        get => _tabIndex == BrowseTab;
        set => SelectTab(value, BrowseTab);
    }

    public bool IsInstalledTab
    {
        get => _tabIndex == InstalledTab;
        set => SelectTab(value, InstalledTab);
    }

    public bool IsUpdatesTab
    {
        get => _tabIndex == UpdatesTab;
        set => SelectTab(value, UpdatesTab);
    }

    private void SelectTab(bool value, int tab)
    {
        if (value)
        {
            TabIndex = tab;
        }
        else
        {
            // A tab's button clicked again stays checked: one tab is always selected.
            Ui.Post(() =>
            {
                OnPropertyChanged(nameof(IsBrowseTab));
                OnPropertyChanged(nameof(IsInstalledTab));
                OnPropertyChanged(nameof(IsUpdatesTab));
            });
        }
    }

    public string UpdatesLabel => _updates.Count == 0
        ? Localizer.Get("plugins.page.updates", "Updates")
        : Localizer.Format("plugins.page.updatesCount", "Updates {0}", _updates.Count);

    public bool HasUpdates => _updates.Count > 0;

    public string UpdatesCount => _updates.Count.ToString(CultureInfo.CurrentCulture);

    /// <summary>Browse searches the gallery (Enter, or the tab's first showing); Installed and Updates filter as you type.</summary>
    public string Search
    {
        get => _search;
        set
        {
            if (SetField(ref _search, value ?? string.Empty) && _tabIndex != BrowseTab)
            {
                Rebuild();
            }
        }
    }

    public string SearchPlaceholder => _tabIndex == BrowseTab
        ? Localizer.Get("plugins.page.searchGallery", "Search the Plugin Gallery (Enter)")
        : Localizer.Get("plugins.page.filterPlugins", "Filter plugins");

    public bool IncludePrerelease
    {
        get => _shell.Workbench.Settings.GetBoolean(ShellHost.PluginPrereleaseSetting);
        set
        {
            if (value != IncludePrerelease)
            {
                _ = SetPrereleaseAsync(value);
            }
        }
    }

    private async Task SetPrereleaseAsync(bool value)
    {
        await _shell.Workbench.Settings.SetAsync(ShellHost.PluginPrereleaseSetting, value, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
        OnPropertyChanged(nameof(IncludePrerelease));
        if (_tabIndex == BrowseTab)
        {
            await SearchNowAsync().ConfigureAwait(true);
        }
    }

    public string Sources => string.Join(", ", _shell.PluginSources());

    public string SourcesText => Localizer.Format("plugins.page.sources", "Sources: {0}", Sources);

    public ObservableCollection<PluginEntryViewModel> Rows { get; } = [];

    public PluginEntryViewModel? Selected
    {
        get => _selected;
        set
        {
            if (value is { IsHeader: true })
            {
                value = null;
            }

            if (SetField(ref _selected, value))
            {
                Details = value is null ? null : new PluginDetailsViewModel(this, value);
            }
        }
    }

    public PluginDetailsViewModel? Details
    {
        get => _details;
        private set
        {
            if (SetField(ref _details, value))
            {
                OnPropertyChanged(nameof(HasDetails));
            }
        }
    }

    public bool HasDetails => _details is not null;

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetField(ref _isLoading, value);
    }

    /// <summary>A download or an install is running: install and update wait.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        internal set
        {
            if (SetField(ref _isBusy, value))
            {
                Details?.Refresh();
            }
        }
    }

    /// <summary>What the gallery is doing or last did (searching, downloading, installed, an error).</summary>
    public string? Status
    {
        get => _status;
        internal set
        {
            if (SetField(ref _status, value))
            {
                OnPropertyChanged(nameof(HasStatus));
            }
        }
    }

    public bool HasStatus => !string.IsNullOrEmpty(_status);

    public bool IsEmpty => Rows.Count == 0 && !_isLoading;

    public string EmptyText => _tabIndex switch
    {
        BrowseTab => _search.Length > 0
            ? Localizer.Get("plugins.page.noPluginsFound", "No plugins found.")
            : Localizer.Get("plugins.page.galleryIsEmpty", "The Plugin Gallery has no plugins yet."),
        UpdatesTab => Localizer.Get("plugins.page.upToDate", "Your gallery plugins are up to date."),
        _ => _search.Length > 0
            ? Localizer.Get("plugins.page.noPluginsMatch", "No installed plugin matches.")
            : Localizer.Get("plugins.noPluginsAreInstalledPutPlugins", "No plugins are installed. Put plugins in the user plugins folder or pass --plugin-dir."),
    };

    /// <summary>The changes that apply at the next start: turned off or on, uninstalled, updated.</summary>
    public string PendingText { get; private set; } = string.Empty;

    public bool HasPending => PendingText.Length > 0;

    public ICommand RefreshCommand { get; }

    public ICommand OpenSettingsCommand { get; }

    public ICommand OpenFolderCommand { get; }

    public ICommand RestartCommand { get; }

    public ICommand UpdateAllCommand { get; }

    internal ShellHost Shell => _shell;

    /// <summary>The gallery plugins with newer versions (the shell's check sets them).</summary>
    internal IReadOnlyList<PluginUpdate> Updates
    {
        get => _updates;
        set
        {
            _updates = value;
            OnPropertyChanged(nameof(UpdatesLabel));
            OnPropertyChanged(nameof(HasUpdates));
            OnPropertyChanged(nameof(UpdatesCount));
            (UpdateAllCommand as RelayCommand)?.RaiseCanExecuteChanged();
            if (_tabIndex == UpdatesTab)
            {
                Rebuild();
            }
        }
    }

    /// <summary>Searches the gallery for <see cref="Search"/> now (Enter in the search box, the Browse tab's first showing).</summary>
    public async Task SearchNowAsync()
    {
        // A search that a newer one overtook leaves the list to it.
        var generation = ++_searchGeneration;
        IsLoading = true;
        Status = null;
        Rows.Clear();
        Selected = null;
        Changed();
        IReadOnlyList<GalleryPlugin> results;
        string? error = null;
        try
        {
            results = await _shell.SearchPluginGalleryAsync(_search, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or IOException or TaskCanceledException)
        {
            results = [];
            error = Localizer.Format("plugins.page.searchFailed", "The gallery can't be searched: {0}", ex.Message);
        }

        if (generation != _searchGeneration)
        {
            return;
        }

        _results = results;
        IsLoading = false;
        Status = error;
        if (_tabIndex == BrowseTab)
        {
            Rebuild();
        }
    }

    private async Task RefreshAsync()
    {
        switch (_tabIndex)
        {
            case BrowseTab:
                await SearchNowAsync().ConfigureAwait(true);
                break;
            case UpdatesTab:
                IsLoading = true;
                Changed();
                try
                {
                    await _shell.CheckPluginUpdatesAsync(interactive: true).ConfigureAwait(true);
                }
                finally
                {
                    IsLoading = false;
                    Rebuild();
                }

                break;
            default:
                Installed.Refresh();
                break;
        }
    }

    /// <summary>Rebuilds the list for the tab, keeping the selected plugin selected.</summary>
    internal void Rebuild()
    {
        var keep = _selected?.Id;
        Rows.Clear();
        switch (_tabIndex)
        {
            case BrowseTab:
                foreach (var plugin in _results)
                {
                    Rows.Add(PluginEntryViewModel.FromGallery(plugin, InstalledRow(plugin.Id), PendingChange(plugin.Id)));
                }

                break;
            case UpdatesTab:
                foreach (var update in _updates.Where(u => Matches(u.Id, InstalledRow(u.Id)?.Name, null, null)))
                {
                    Rows.Add(PluginEntryViewModel.FromUpdate(update, InstalledRow(update.Id)));
                }

                break;
            default:
                var rows = Installed.Plugins.Where(r => Matches(r.Id, r.Name, r.Description, r.Publisher)).ToList();
                AddGroup(Localizer.Get("plugins.page.installedGroup", "Installed"), rows.Where(r => !r.IsBuiltIn));
                AddGroup(Localizer.Get("plugins.page.builtInGroup", "Built-in"), rows.Where(r => r.IsBuiltIn));
                break;
        }

        PendingText = PendingSummary();
        _selected = null;
        if (keep is not null && Rows.FirstOrDefault(r => !r.IsHeader && string.Equals(r.Id, keep, StringComparison.OrdinalIgnoreCase)) is { } again)
        {
            _selected = again;
            Details = new PluginDetailsViewModel(this, again);
        }
        else
        {
            Details = null;
        }

        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(PendingText));
        OnPropertyChanged(nameof(HasPending));
        OnPropertyChanged(nameof(Sources));
        OnPropertyChanged(nameof(SourcesText));
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyText));
    }

    private void AddGroup(string title, IEnumerable<PluginRowViewModel> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0)
        {
            return;
        }

        Rows.Add(PluginEntryViewModel.Header($"{title} ({list.Count.ToString(CultureInfo.CurrentCulture)})"));
        foreach (var row in list)
        {
            Rows.Add(PluginEntryViewModel.FromInstalled(row));
        }
    }

    private bool Matches(string id, string? name, string? description, string? publisher) =>
        _search.Length == 0
        || new[] { id, name, description, publisher }.Any(t => t?.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase) == true);

    internal PluginRowViewModel? InstalledRow(string id) => Installed.Plugins.FirstOrDefault(r => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));

    internal PluginPendingChange PendingChange(string id) => _shell.PendingPluginChange(id);

    private string PendingSummary()
    {
        var changes = new List<string>();
        foreach (var row in Installed.Plugins)
        {
            switch (row.Pending)
            {
                case PluginPendingChange.Uninstall:
                    changes.Add(Localizer.Format("plugins.page.pendingUninstall", "{0} is uninstalled", row.Name));
                    break;
                case PluginPendingChange.Update:
                    changes.Add(Localizer.Format("plugins.page.pendingUpdate", "{0} is updated", row.Name));
                    break;
                default:
                    if (row.TurnsOffAtRestart)
                    {
                        changes.Add(Localizer.Format("plugins.page.pendingOff", "{0} is turned off", row.Name));
                    }
                    else if (row.TurnsOnAtRestart)
                    {
                        changes.Add(Localizer.Format("plugins.page.pendingOn", "{0} is turned on", row.Name));
                    }

                    break;
            }
        }

        return changes.Count == 0 ? string.Empty : Localizer.Format("plugins.page.pendingChanges", "At the next start: {0}.", string.Join(", ", changes));
    }
}

/// <summary>What an entry of the Plugins page's list is.</summary>
public enum PluginEntryKind
{
    Header,
    Installed,
    Gallery,
    Update,
}

/// <summary>A row of the Plugins page's list: a group's heading, an installed plugin, a gallery plugin or an update.</summary>
public sealed class PluginEntryViewModel
{
    private PluginEntryViewModel(PluginEntryKind kind, string id, string name)
    {
        Kind = kind;
        Id = id;
        Name = name;
    }

    public PluginEntryKind Kind { get; }

    public bool IsHeader => Kind == PluginEntryKind.Header;

    public string Id { get; }

    public string Name { get; }

    public string Byline { get; private init; } = string.Empty;

    public string Description { get; private init; } = string.Empty;

    public bool HasDescription => Description.Length > 0;

    public string Version { get; private init; } = string.Empty;

    public bool HasVersion => Version.Length > 0;

    /// <summary>The state badge's text (Turned off, Failed, Incompatible, Installed, an update's version…).</summary>
    public string Badge { get; private init; } = string.Empty;

    public PluginBadgeKind BadgeKind { get; private init; }

    public bool HasBadge => Badge.Length > 0;

    public bool BadgeError => BadgeKind == PluginBadgeKind.Error;

    public bool BadgeWarning => BadgeKind == PluginBadgeKind.Warning;

    public bool BadgeMuted => BadgeKind == PluginBadgeKind.Muted;

    public bool BadgeInstalled => BadgeKind == PluginBadgeKind.Installed;

    public bool BadgeUpdate => BadgeKind == PluginBadgeKind.Update;

    /// <summary>A plugin that doesn't run (turned off, or can't load): drawn dimmed.</summary>
    public bool IsInactive { get; private init; }

    public double RowOpacity => IsInactive ? 0.6 : 1;

    /// <summary>The avatar's letter: the name's first letter or digit (.NET Tests: N), not a leading dot or symbol.</summary>
    public string Initial => IsHeader ? string.Empty : AvatarInitial(Name);

    internal static string AvatarInitial(string name) =>
        name.FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0' ? char.ToUpperInvariant(c).ToString() : string.Empty;

    /// <summary>One of the icon palette's colors, by the id (as the Package Manager's avatars).</summary>
    public int AvatarColor => IsHeader ? 0 : Id.Sum(c => char.ToLowerInvariant(c)) % 5;

    public bool AvatarGreen => AvatarColor == 1;

    public bool AvatarPurple => AvatarColor == 2;

    public bool AvatarOrange => AvatarColor == 3;

    public bool AvatarTan => AvatarColor == 4;

    public string AccessibleName => IsHeader ? Name : HasBadge ? $"{Name}, {Badge}" : Name;

    internal PluginRowViewModel? Installed { get; private init; }

    internal GalleryPlugin? Gallery { get; private init; }

    internal PluginUpdate? Update { get; private init; }

    internal static PluginEntryViewModel Header(string title) => new(PluginEntryKind.Header, string.Empty, title);

    internal static PluginEntryViewModel FromInstalled(PluginRowViewModel row)
    {
        var (badge, kind) = InstalledBadge(row);
        return new PluginEntryViewModel(PluginEntryKind.Installed, row.Id, row.Name)
        {
            Installed = row,
            Byline = row.Publisher is { Length: > 0 } publisher ? Localizer.Format("plugins.page.byPublisher", "by {0}", publisher) : row.Id,
            Description = row.Description ?? (row.HasError ? row.Error ?? string.Empty : string.Empty),
            Version = row.Version,
            Badge = badge,
            BadgeKind = kind,
            IsInactive = row.TurnedOff || row.Plugin.State is PluginState.Disabled or PluginState.Invalid or PluginState.Incompatible or PluginState.Failed,
        };
    }

    internal static PluginEntryViewModel FromGallery(GalleryPlugin plugin, PluginRowViewModel? installed, PluginPendingChange pending)
    {
        var byline = new List<string>();
        if (plugin.Authors is { Length: > 0 } authors)
        {
            byline.Add(Localizer.Format("plugins.page.byPublisher", "by {0}", authors));
        }

        byline.Add(Localizer.Format("plugins.page.downloads", "{0} downloads", Downloads(plugin.TotalDownloads)));
        var (badge, kind) = installed is null
            ? (string.Empty, PluginBadgeKind.None)
            : pending != PluginPendingChange.None
                ? (Localizer.Get("plugins.page.waitingForRestart", "Restart needed"), PluginBadgeKind.Warning)
                : installed.Version == plugin.Version
                    ? (Localizer.Get("plugins.page.installedBadge", "Installed"), PluginBadgeKind.Installed)
                    : (Localizer.Format("plugins.page.installedVersion", "{0} installed", installed.Version), PluginBadgeKind.Muted);
        return new PluginEntryViewModel(PluginEntryKind.Gallery, plugin.Id, plugin.Title is { Length: > 0 } title ? title : plugin.Id)
        {
            Gallery = plugin,
            Installed = installed,
            Byline = string.Join(" · ", byline),
            Description = plugin.Description ?? string.Empty,
            Version = plugin.Version,
            Badge = badge,
            BadgeKind = kind,
        };
    }

    internal static PluginEntryViewModel FromUpdate(PluginUpdate update, PluginRowViewModel? installed) =>
        new(PluginEntryKind.Update, update.Id, installed?.Name ?? update.Id)
        {
            Update = update,
            Installed = installed,
            Byline = installed?.Publisher is { Length: > 0 } publisher ? Localizer.Format("plugins.page.byPublisher", "by {0}", publisher) : update.Id,
            Description = installed?.Description ?? string.Empty,
            Version = update.Installed,
            Badge = "→ " + update.Available,
            BadgeKind = PluginBadgeKind.Update,
        };

    private static (string Text, PluginBadgeKind Kind) InstalledBadge(PluginRowViewModel row) => row.Pending switch
    {
        PluginPendingChange.Uninstall => (Localizer.Get("plugins.page.uninstalledAtRestart", "Uninstalled at restart"), PluginBadgeKind.Warning),
        PluginPendingChange.Update => (Localizer.Get("plugins.page.updatedAtRestart", "Updated at restart"), PluginBadgeKind.Warning),
        _ when row.TurnsOffAtRestart => (Localizer.Get("plugins.page.offAtRestart", "Off at restart"), PluginBadgeKind.Warning),
        _ when row.TurnsOnAtRestart => (Localizer.Get("plugins.page.onAtRestart", "On at restart"), PluginBadgeKind.Warning),
        _ => row.Plugin.State switch
        {
            PluginState.Disabled => (Localizer.Get("plugins.page.turnedOff", "Turned off"), PluginBadgeKind.Muted),
            PluginState.Failed => (Localizer.Get("plugins.page.failed", "Failed"), PluginBadgeKind.Error),
            PluginState.Invalid => (Localizer.Get("plugins.page.invalid", "Invalid"), PluginBadgeKind.Error),
            PluginState.Incompatible => (Localizer.Get("plugins.page.incompatible", "Incompatible"), PluginBadgeKind.Error),
            _ when row.Plugin.IsDebugged => (Localizer.Get("plugins.page.debugging", "Debugging"), PluginBadgeKind.Muted),
            _ => (string.Empty, PluginBadgeKind.None),
        },
    };

    internal static string Downloads(long count) => count switch
    {
        >= 1_000_000 => (count / 1_000_000d).ToString("0.#", CultureInfo.CurrentCulture) + "M",
        >= 1_000 => (count / 1_000d).ToString("0.#", CultureInfo.CurrentCulture) + "K",
        _ => count.ToString(CultureInfo.CurrentCulture),
    };
}

public enum PluginBadgeKind
{
    None,
    Muted,
    Installed,
    Update,
    Warning,
    Error,
}

/// <summary>A row of the details' facts: a label and its value.</summary>
public sealed record PluginFact(string Label, string Value);

/// <summary>The Plugins page's details of the selected plugin: what it is, its state, and what can be done with it.</summary>
public sealed class PluginDetailsViewModel : ObservableObject
{
    private readonly PluginsPageViewModel _page;
    private readonly PluginEntryViewModel _entry;
    private string? _selectedVersion;

    internal PluginDetailsViewModel(PluginsPageViewModel page, PluginEntryViewModel entry)
    {
        _page = page;
        _entry = entry;
        var installed = entry.Installed;
        var manifest = installed?.Plugin.Manifest;
        Name = entry.Name;
        Id = entry.Id;
        Byline = entry.Byline;
        Description = entry.Gallery?.Description ?? manifest?.Description ?? string.Empty;
        Versions = entry.Gallery is { } gallery ? (gallery.Versions.Count > 0 ? [.. gallery.Versions.Reverse()] : [gallery.Version]) : [];
        _selectedVersion = Versions.Count > 0 ? Versions[0] : null;
        ProjectUrl = entry.Gallery?.ProjectUrl;
        Facts = BuildFacts(entry, installed);
        Contributions = installed is null ? [] : ContributionSummary(manifest?.Contributes);
        Permissions = installed?.Plugin.Manifest?.Permissions is { Length: > 0 } permissions ? [.. permissions.Select(p => "• " + ShellHost.PermissionText(p))] : [];

        ToggleCommand = new RelayCommand(() => installed?.ToggleCommand.Execute(null));
        UninstallCommand = new RelayCommand(() => installed?.UninstallCommand.Execute(null));
        InstallCommand = new RelayCommand(() => _ = InstallAsync());
        UpdateCommand = new RelayCommand(() =>
        {
            if (entry.Update is { } update)
            {
                _ = _page.Shell.StagePluginUpdatesAsync([update]);
            }
        });
        CancelChangeCommand = new RelayCommand(() => _page.Shell.CancelPendingPluginChange(entry.Id));
        RestartCommand = page.RestartCommand;
        OpenProjectCommand = new RelayCommand(() =>
        {
            if (ProjectUrl is { Length: > 0 } url)
            {
                _page.Shell.OpenUrl(url);
            }
        });
        OpenFolderCommand = new RelayCommand(() =>
        {
            if (installed is null)
            {
                return;
            }

            try
            {
                _page.Shell.RevealPath(installed.Plugin.InstallPath);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                _page.Shell.Workbench.Notifications.Error(Localizer.Format("msg.shellHost.couldNotOpen", "Could not open {0}: {1}", installed.Plugin.InstallPath, ex.Message));
            }
        });
    }

    public string Name { get; }

    public string Id { get; }

    public string Byline { get; }

    public string Initial => _entry.Initial;

    public bool AvatarGreen => _entry.AvatarGreen;

    public bool AvatarPurple => _entry.AvatarPurple;

    public bool AvatarOrange => _entry.AvatarOrange;

    public bool AvatarTan => _entry.AvatarTan;

    public string Description { get; }

    public bool HasDescription => Description.Length > 0;

    public IReadOnlyList<PluginFact> Facts { get; }

    public IReadOnlyList<string> Contributions { get; }

    public bool HasContributions => Contributions.Count > 0;

    public IReadOnlyList<string> Permissions { get; }

    public bool HasPermissions => Permissions.Count > 0;

    public string? ProjectUrl { get; }

    public bool HasProjectUrl => !string.IsNullOrEmpty(ProjectUrl);

    public bool CanOpenFolder => _entry.Installed is { Plugin.IsBuiltIn: false };

    // ------------------------------------------------------------------ the notice under the heading

    /// <summary>Why it doesn't run, or what changes at the next start.</summary>
    public string Notice => _entry.Installed is { } row
        ? row.HasError ? row.Error ?? string.Empty
        : row.Pending switch
        {
            PluginPendingChange.Uninstall => Localizer.Get("plugins.page.noticeUninstall", "It is uninstalled at the next start."),
            PluginPendingChange.Update => Localizer.Get("plugins.page.noticeUpdate", "Its update applies at the next start."),
            _ when row.TurnsOffAtRestart => Localizer.Get("plugins.page.noticeOff", "It is turned off from the next start."),
            _ when row.TurnsOnAtRestart => Localizer.Get("plugins.page.noticeOn", "It is turned on from the next start."),
            _ when row.TurnedOff => Localizer.Get("plugins.page.noticeTurnedOff", "It is turned off: it doesn't load."),
            _ => string.Empty,
        }
        : string.Empty;

    public bool HasNotice => Notice.Length > 0;

    public bool NoticeIsError => _entry.Installed is { HasError: true };

    public bool NoticeIsRestart => HasNotice && !NoticeIsError && IsPending;

    private bool IsPending => _entry.Installed is { } row && (row.Pending != PluginPendingChange.None || row.TurnsOffAtRestart || row.TurnsOnAtRestart);

    /// <summary>An uninstall or update from the gallery waits: it can be cancelled.</summary>
    public bool CanCancelChange => _entry.Installed is { Pending: not PluginPendingChange.None };

    // ------------------------------------------------------------------ actions

    public bool IsGallery => _entry.Kind == PluginEntryKind.Gallery;

    public bool IsUpdate => _entry.Kind == PluginEntryKind.Update;

    public bool IsInstalled => _entry.Kind == PluginEntryKind.Installed;

    public IReadOnlyList<string> Versions { get; }

    public string? SelectedVersion
    {
        get => _selectedVersion;
        set
        {
            if (SetField(ref _selectedVersion, value))
            {
                OnPropertyChanged(nameof(InstallLabel));
                OnPropertyChanged(nameof(CanInstall));
            }
        }
    }

    public string InstallLabel => _entry.Installed is null
        ? Localizer.Get("plugins.page.install", "Install")
        : _page.PendingChange(_entry.Id) != PluginPendingChange.None
            ? Localizer.Get("plugins.page.waitingForRestart", "Restart needed")
            : _entry.Installed.Version == _selectedVersion
                ? Localizer.Get("plugins.page.installedBadge", "Installed")
                : Localizer.Get("plugins.page.installThisVersion", "Install This Version");

    public bool CanInstall => !_page.IsBusy && _selectedVersion is not null && _page.PendingChange(_entry.Id) == PluginPendingChange.None
        && _entry.Installed?.Version != _selectedVersion;

    public string ToggleTitle => _entry.Installed?.ToggleTitle ?? string.Empty;

    public bool CanToggle => IsInstalled && _entry.Installed!.CanToggle;

    public bool CanUninstall => IsInstalled && _entry.Installed!.CanUninstall;

    public string UpdateLabel => _entry.Update is { } update ? Localizer.Format("plugins.page.updateTo", "Update to {0}", update.Available) : string.Empty;

    public bool CanUpdate => !_page.IsBusy;

    public ICommand ToggleCommand { get; }

    public ICommand UninstallCommand { get; }

    public ICommand InstallCommand { get; }

    public ICommand UpdateCommand { get; }

    public ICommand CancelChangeCommand { get; }

    public ICommand RestartCommand { get; }

    public ICommand OpenProjectCommand { get; }

    public ICommand OpenFolderCommand { get; }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(CanInstall));
        OnPropertyChanged(nameof(InstallLabel));
        OnPropertyChanged(nameof(CanUpdate));
    }

    private async Task InstallAsync()
    {
        if (_entry.Gallery is { } plugin && _selectedVersion is { } version)
        {
            await _page.Shell.InstallFromGalleryAsync(plugin, version).ConfigureAwait(true);
        }
    }

    private static List<PluginFact> BuildFacts(PluginEntryViewModel entry, PluginRowViewModel? installed)
    {
        var facts = new List<PluginFact>();
        void Add(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                facts.Add(new PluginFact(label, value));
            }
        }

        if (entry.Gallery is { } gallery)
        {
            Add(Localizer.Get("plugins.page.factId", "ID"), gallery.Id);
            Add(Localizer.Get("plugins.page.factLatest", "Latest version"), gallery.Version);
            Add(Localizer.Get("plugins.page.factInstalled", "Installed"), installed?.Version);
            Add(Localizer.Get("plugins.page.factAuthors", "Authors"), gallery.Authors);
            Add(Localizer.Get("plugins.page.factDownloads", "Downloads"), gallery.TotalDownloads.ToString("N0", CultureInfo.CurrentCulture));
            Add(Localizer.Get("plugins.page.factSource", "Source"), gallery.Source);
            return facts;
        }

        if (entry.Update is { } update)
        {
            Add(Localizer.Get("plugins.page.factId", "ID"), update.Id);
            Add(Localizer.Get("plugins.page.factInstalled", "Installed"), update.Installed);
            Add(Localizer.Get("plugins.page.factAvailable", "Available"), update.Available);
            Add(Localizer.Get("plugins.page.factSource", "Source"), update.Source);
            return facts;
        }

        if (installed is null)
        {
            return facts;
        }

        var plugin = installed.Plugin;
        Add(Localizer.Get("plugins.page.factId", "ID"), plugin.Id);
        Add(Localizer.Get("plugins.page.factVersion", "Version"), installed.Version);
        Add(Localizer.Get("plugins.page.factPublisher", "Publisher"), installed.Publisher);
        Add(Localizer.Get("plugins.page.factState", "State"), installed.State);
        Add(Localizer.Get("plugins.page.factOrigin", "Origin"), plugin.IsBuiltIn
            ? Localizer.Get("plugins.page.originBuiltIn", "Built into Codalus IDE")
            : plugin.IsDebugged
                ? Localizer.Get("plugins.page.originDebugged", "Under development, with a debugger")
                : installed.CanUninstall || installed.Pending != PluginPendingChange.None
                    ? Localizer.Get("plugins.page.originGallery", "Installed from the Plugin Gallery")
                    : Localizer.Get("plugins.page.originFolder", "Installed in a plugins folder"));
        Add(Localizer.Get("plugins.page.factHost", "Runs in"), HostText(plugin));
        Add(Localizer.Get("plugins.page.factApi", "Plugin API"), plugin.Manifest?.Engines.Codalus);
        Add(Localizer.Get("plugins.page.factPerformance", "Performance"), installed.Performance.TrimStart(' ', '·').Trim());
        return facts;
    }

    private static string HostText(PluginDescription plugin)
    {
        var group = plugin.HostGroup;
        var workspace = group.StartsWith(PluginDescription.WorkspaceGroupPrefix, StringComparison.Ordinal);
        var name = workspace ? group[PluginDescription.WorkspaceGroupPrefix.Length..] : group;
        var text = name switch
        {
            "builtin" => Localizer.Get("plugins.page.hostBuiltIn", "The built-in plugins' host"),
            "default" => Localizer.Get("plugins.page.hostDefault", "The shared plugin host"),
            PluginDescription.DebugGroup => Localizer.Get("plugins.page.hostDebug", "A debugged host of its own"),
            _ => Localizer.Get("plugins.page.hostDedicated", "A host of its own"),
        };
        return workspace ? Localizer.Format("plugins.page.hostWorkspace", "{0}, on the workspace's machine", text) : text;
    }

    private static List<string> ContributionSummary(ManifestContributions? contributes)
    {
        var list = new List<string>();
        if (contributes is null)
        {
            return list;
        }

        void Add(int count, Func<string> one, Func<int, string> many)
        {
            if (count > 0)
            {
                list.Add(count == 1 ? one() : many(count));
            }
        }

        Add(contributes.Commands?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneCommand", "1 command"), n => Localizer.Format("msg.pluginsPage.commands", "{0} commands", n));
        Add(contributes.ToolWindows?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneToolWindow", "1 tool window"), n => Localizer.Format("msg.pluginsPage.toolWindows", "{0} tool windows", n));
        Add(contributes.Settings?.Properties?.Count ?? 0, () => Localizer.Get("msg.pluginsPage.oneSetting", "1 setting"), n => Localizer.Format("msg.pluginsPage.settings", "{0} settings", n));
        Add(contributes.Languages?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneLanguage", "1 language"), n => Localizer.Format("msg.pluginsPage.languages", "{0} languages", n));
        Add(contributes.LanguageServers?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneLanguageServer", "1 language server"), n => Localizer.Format("msg.pluginsPage.languageServers", "{0} language servers", n));
        Add(contributes.Themes?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneColorTheme", "1 color theme"), n => Localizer.Format("msg.pluginsPage.colorThemes", "{0} color themes", n));
        Add(contributes.IconThemes?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneIconTheme", "1 icon theme"), n => Localizer.Format("msg.pluginsPage.iconThemes", "{0} icon themes", n));
        Add(contributes.Debuggers?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneDebugger", "1 debugger"), n => Localizer.Format("msg.pluginsPage.debuggers", "{0} debuggers", n));
        Add(contributes.CustomEditors?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneCustomEditor", "1 custom editor"), n => Localizer.Format("msg.pluginsPage.customEditors", "{0} custom editors", n));
        Add(contributes.Snippets?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneSnippetFile", "1 snippet file"), n => Localizer.Format("msg.pluginsPage.snippetFiles", "{0} snippet files", n));
        Add(contributes.HostingProviders?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneGitHostingProvider", "1 Git hosting provider"), n => Localizer.Format("msg.pluginsPage.gitHostingProviders", "{0} Git hosting providers", n));
        Add(contributes.LanguageModelProviders?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneModelProvider", "1 model provider"), n => Localizer.Format("msg.pluginsPage.modelProviders", "{0} model providers", n));
        Add(contributes.AiTools?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneAiTool", "1 AI tool"), n => Localizer.Format("msg.pluginsPage.aiTools", "{0} AI tools", n));
        Add(contributes.Authentication?.Length ?? 0, () => Localizer.Get("msg.pluginsPage.oneSignInProvider", "1 sign-in provider"), n => Localizer.Format("msg.pluginsPage.signInProviders", "{0} sign-in providers", n));
        return list;
    }
}
