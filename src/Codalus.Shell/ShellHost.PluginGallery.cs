using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Menus;
using Codalus.Workbench.Plugins;
using Codalus.Workbench.Settings;

namespace Codalus.Shell;

/// <summary>
/// The Plugin Gallery (M22c, ADR 0060): plugins from NuGet sources, searched, installed with their permissions shown
/// first, updated (automatically once a day with <c>plugins.autoUpdate</c>) and uninstalled. The Plugins page
/// (<see cref="PluginsPageViewModel"/>) shows it: its Browse tab searches and installs, Installed uninstalls, Updates
/// updates. Updates and uninstalls apply at the next start.
/// </summary>
public sealed partial class ShellHost
{
    public const string PluginSourcesSetting = "plugins.sources";
    public const string PluginSignatureSetting = "plugins.requireSignature";
    public const string PluginAutoUpdateSetting = "plugins.autoUpdate";
    public const string PluginPrereleaseSetting = "plugins.prerelease";

    private static readonly HttpClient s_galleryHttp = new() { Timeout = TimeSpan.FromSeconds(100), DefaultRequestHeaders = { { "User-Agent", "Codalus-IDE/" + ShellInfo.Version } } };

    private PluginInstaller? _pluginInstaller;
    private PluginStore? _pluginStore;
    private PluginsPageViewModel? _pluginsPage;

    /// <summary>The Plugins page (a tool window among the documents): the gallery, the installed plugins and their updates.</summary>
    public PluginsPageViewModel PluginsPage => _pluginsPage ??= new PluginsPageViewModel(this, PluginList);

    /// <summary>Shows the Plugins page on <paramref name="tab"/> (<see cref="PluginsPageViewModel.BrowseTab"/>, <see cref="PluginsPageViewModel.InstalledTab"/> or <see cref="PluginsPageViewModel.UpdatesTab"/>).</summary>
    public void ShowPluginsPage(int tab)
    {
        PluginsPage.TabIndex = tab;
        Layout.ShowToolWindow(BuiltIns.PluginsWindow, focus: true);
    }

    private bool IsPluginFromGallery(string id) => _pluginStore?.FromGalleries.Any(p => string.Equals(p.Plugin.Id, id, StringComparison.OrdinalIgnoreCase)) == true;

    internal PluginPendingChange PendingPluginChange(string id) =>
        _pluginStore?.Pending.FirstOrDefault(p => string.Equals(p.Key, id, StringComparison.OrdinalIgnoreCase)) is { Key: not null } pending
            ? pending.Value is null ? PluginPendingChange.Uninstall : PluginPendingChange.Update
            : PluginPendingChange.None;

    /// <summary>The plugin sources the gallery searches, in order.</summary>
    internal IReadOnlyList<string> PluginSources() => _pluginStore?.Sources() ?? [];

    /// <summary>Searches the plugin sources (the Plugins page's Browse tab).</summary>
    internal Task<IReadOnlyList<GalleryPlugin>> SearchPluginGalleryAsync(string query, CancellationToken cancellationToken) =>
        _pluginStore is { } store ? Task.Run(() => store.SearchAsync(query, 50, cancellationToken), cancellationToken) : Task.FromResult<IReadOnlyList<GalleryPlugin>>([]);

    /// <summary>Cancels a plugin's update or uninstall that waits for the next start.</summary>
    internal void CancelPendingPluginChange(string id) => _pluginStore?.CancelPending(id);

    /// <summary>Uninstalls a plugin installed from a gallery, at the next start, once the user confirms.</summary>
    public async Task UninstallPluginAsync(string id)
    {
        if (_pluginStore is not { } store || store.FromGalleries.FirstOrDefault(p => string.Equals(p.Plugin.Id, id, StringComparison.OrdinalIgnoreCase)).Plugin is not { } target)
        {
            return;
        }

        if (await Dialogs.ConfirmAsync($"Uninstall {target.DisplayName}?", "It is removed at the next start.", "Uninstall", danger: true).ConfigureAwait(true))
        {
            store.Uninstall(target.Id);
        }
    }

    /// <summary>The installer and store (before plugins are discovered: pending changes apply first), settings, commands and the window.</summary>
    private void InitializePluginGallery()
    {
        _pluginInstaller = new PluginInstaller(Paths.PluginsDirectory, Workbench.Platform);
        _pluginStore = new PluginStore(Plugins, new PluginGallery(s_galleryHttp), _pluginInstaller, Paths.PluginsDirectory, Workbench.Platform)
        {
            Sources = () => Workbench.Settings.GetValue(PluginSourcesSetting) is { ValueKind: JsonValueKind.Array } sources
                ? [.. sources.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!)]
                : [Codalus.Workbench.Plugins.PluginGallery.NuGetOrg],
            SignaturePolicy = () => Workbench.Settings.GetString(PluginSignatureSetting, "nugetOrg"),
            Prerelease = () => Workbench.Settings.GetBoolean(PluginPrereleaseSetting),
        };
        _pluginStore.Changed += (_, _) => Ui.Post(() =>
        {
            PluginList.Refresh(); // a row's waiting change, and whether it can still be uninstalled (the page follows it)
        });

        Workbench.Settings.Register(
        [
            SettingDescriptor.Create(PluginSourcesSetting, $"[\"{Codalus.Workbench.Plugins.PluginGallery.NuGetOrg}\"]", SettingType.StringArray, ContributionSource.Shell) with
            {
                Title = "Plugin Sources", Category = "Plugins", Scope = SettingScope.User,
                Description = "NuGet v3 sources (service index URLs) the Plugin Gallery searches for plugins, in order.",
            },
            SettingDescriptor.Create(PluginSignatureSetting, "\"nugetOrg\"", SettingType.String, ContributionSource.Shell) with
            {
                Title = "Require Signed Plugins", Category = "Plugins", Scope = SettingScope.User,
                Description = "Which sources' plugin packages must be signed (checked with dotnet nuget verify).",
                Enum = ["nugetOrg", "all", "none"],
                EnumDescriptions = ["Packages from nuget.org", "Packages from every source", "None"],
            },
            SettingDescriptor.Create(PluginAutoUpdateSetting, "true", SettingType.Boolean, ContributionSource.Shell) with
            {
                Title = "Update Plugins Automatically", Category = "Plugins", Scope = SettingScope.User,
                Description = "Once a day, download the newer versions of plugins installed from the gallery; they apply at the next start.",
            },
            SettingDescriptor.Create(PluginPrereleaseSetting, "false", SettingType.Boolean, ContributionSource.Shell) with
            {
                Title = "Include Prerelease Plugins", Category = "Plugins", Scope = SettingScope.User,
                Description = "Offer and update to prerelease versions of plugins.",
            },
        ]);

        Workbench.Commands.Register(
            new CommandDescriptor("plugins.browse", "Browse Plugins…", ContributionSource.Shell) { Category = "Plugins" },
            (_, _) =>
            {
                Ui.Post(() => ShowPluginsPage(PluginsPageViewModel.BrowseTab));
                return Task.FromResult<JsonElement?>(null);
            });
        Workbench.Commands.Register(
            new CommandDescriptor("plugins.checkUpdates", "Check for Plugin Updates", ContributionSource.Shell) { Category = "Plugins" },
            async (_, _) =>
            {
                await Ui.RunAsync(() => CheckPluginUpdatesAsync(interactive: true)).ConfigureAwait(false);
                return null;
            });
        Workbench.Menus.Add([new MenuItemRule(MenuLocations.MenuBar("tools"), "plugins.browse", ContributionSource.Shell) { Group = "plugins", Order = 99 }]);
    }

    /// <summary>Applies updates and uninstalls that waited for this start. Called first in plugin discovery.</summary>
    private void ApplyPendingPluginChanges()
    {
        if (_pluginInstaller?.ApplyPending() is { Count: > 0 } applied)
        {
            Workbench.Log.AppendLine($"[plugins] Applied the waiting changes of {string.Join(", ", applied)}.");
        }
    }

    // ------------------------------------------------------------------ updates

    private string UpdateStampFile => Path.Combine(Paths.State, "plugin-updates.txt");

    /// <summary>At startup: at most once a day, checks the gallery plugins and (with auto-update) stages newer versions.</summary>
    private async Task CheckPluginUpdatesOnStartupAsync()
    {
        if (_pluginStore is null || _pluginStore.FromGalleries.Count == 0)
        {
            return;
        }

        try
        {
            if (File.Exists(UpdateStampFile) && DateTime.TryParse(await File.ReadAllTextAsync(UpdateStampFile).ConfigureAwait(true), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var last) && DateTime.UtcNow - last < TimeSpan.FromDays(1))
            {
                return;
            }
        }
        catch (IOException)
        {
        }

        await CheckPluginUpdatesAsync(interactive: false).ConfigureAwait(true);
    }

    /// <summary>Checks for updates; with auto-update (or when asked), downloads and stages them for the next start.</summary>
    public async Task CheckPluginUpdatesAsync(bool interactive)
    {
        if (_pluginStore is not { } store)
        {
            return;
        }

        var updates = await Task.Run(() => store.CheckUpdatesAsync(CancellationToken.None)).ConfigureAwait(true);
        try
        {
            Directory.CreateDirectory(Paths.State);
            await File.WriteAllTextAsync(UpdateStampFile, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)).ConfigureAwait(true);
        }
        catch (IOException)
        {
        }

        PluginsPage.Updates = [.. updates.Where(u => !store.Pending.ContainsKey(u.Id))];
        if (updates.Count == 0)
        {
            if (interactive)
            {
                StatusBar.ShowMessage("Your gallery plugins are up to date.", TimeSpan.FromSeconds(5));
            }

            return;
        }

        if (Workbench.Settings.GetBoolean(PluginAutoUpdateSetting, true))
        {
            await StagePluginUpdatesAsync(updates).ConfigureAwait(true);
        }
        else if (!interactive)
        {
            var notification = Workbench.Notifications.Info($"Plugin updates are available: {string.Join(", ", updates.Select(u => $"{u.Id} {u.Available}"))}.", "Show Updates");
            if (await notification.Result.ConfigureAwait(true) == "Show Updates")
            {
                ShowPluginsPage(PluginsPageViewModel.UpdatesTab);
            }
        }
    }

    internal async Task StagePluginUpdatesAsync(IReadOnlyList<PluginUpdate> updates)
    {
        if (updates.Count == 0)
        {
            return;
        }

        var task = Workbench.Progress.Begin("Updating plugins", "plugins");
        var page = PluginsPage;
        page.IsBusy = true;
        IReadOnlyList<PluginUpdate> staged;
        try
        {
            staged = await Task.Run(() => _pluginStore!.StageUpdatesAsync(updates, CancellationToken.None)).ConfigureAwait(true);
        }
        finally
        {
            page.IsBusy = false;
            task.End();
        }

        page.Updates = [.. page.Updates.Where(u => !staged.Contains(u))];
        if (staged.Count > 0 && await Workbench.Notifications.Info($"Plugin updates are ready and apply at the next start: {string.Join(", ", staged.Select(u => $"{u.Id} {u.Available}"))}.", "Restart Now").Result.ConfigureAwait(true) == "Restart Now")
        {
            Restart();
        }
    }

    /// <summary>Downloads and checks a plugin, shows its permissions and publisher, and installs it when the user agrees.</summary>
    public async Task<bool> InstallFromGalleryAsync(GalleryPlugin plugin, string version)
    {
        var store = _pluginStore!;
        var page = PluginsPage;
        page.IsBusy = true;
        page.Status = $"Downloading {plugin.Id} {version}…";
        PluginPackage package;
        try
        {
            package = await Task.Run(() => store.DownloadAsync(plugin, version, CancellationToken.None)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException or InvalidOperationException or System.IO.InvalidDataException)
        {
            page.Status = null;
            Workbench.Notifications.Error($"{plugin.Id} {version} can't be installed: {ex.Message}");
            return false;
        }
        finally
        {
            page.IsBusy = false;
        }

        var permissions = package.Permissions.Count == 0
            ? "It declares no permissions."
            : $"It declares these permissions: {string.Join(", ", package.Permissions.Select(PermissionText))}. They say what it does; they aren't enforced, since a .NET plugin runs with your rights.";
        var publisher = package.Signature.Publisher is { } signer ? $"Signed by {signer}." : package.Signature.Signed ? "Signed by its source." : "Not signed.";
        var problem = package.Plugin.State is PluginState.Invalid or PluginState.Incompatible ? $"\n\nIt can't load: {package.Plugin.Error}" : string.Empty;
        if (problem.Length > 0 || !await Dialogs.ConfirmAsync($"Install {package.Plugin.DisplayName} {version}?", $"From {plugin.Source}, by {package.Authors ?? "unknown"}. {publisher}\n\n{permissions}", "Install").ConfigureAwait(true))
        {
            if (problem.Length > 0)
            {
                Workbench.Notifications.Error($"{plugin.Id} {version} can't be installed.{problem}");
            }

            try
            {
                Directory.Delete(package.Folder, recursive: true);
            }
            catch (IOException)
            {
            }

            page.Status = null;
            return false;
        }

        var now = store.Install(package);
        page.Status = now ? $"{package.Plugin.DisplayName} {version} is installed." : $"{package.Plugin.DisplayName} {version} is installed at the next start.";
        PluginList.Refresh();
        return true;
    }

    internal static string PermissionText(string permission) => permission switch
    {
        "network" => "the network",
        "processes" => "starting programs",
        "fileSystem" => "files outside the workspace",
        "secrets" => "stored secrets",
        _ => permission,
    };
}
