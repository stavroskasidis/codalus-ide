using System.Text.Json;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Codalus.Shell.ViewModels;
using Codalus.Tests;
using Codalus.Workbench.Settings;

namespace Codalus.Shell.Tests;

/// <summary>
/// The Plugins page (M22c, ADR 0060; the NuGet Package Manager's shape since 2026-11-30) against a mock NuGet feed: Browse
/// lists and installs, Installed uninstalls, Updates updates, and the changes that wait for a restart show above the list.
/// </summary>
public sealed class PluginGalleryTests
{
    private const string FetcherManifest = """
        {
          "id": "contoso.fetcher", "version": "VERSION", "displayName": "Fetcher", "publisher": "contoso", "description": "Fetches things.",
          "engines": { "codalus": "^1.0.0" },
          "permissions": ["network"],
          "contributes": { "settings": { "title": "Fetcher", "properties": { "fetcher.url": { "type": "string", "default": "https://example.invalid" } } } }
        }
        """;

    private static async Task<ShellFixture> CreateAsync(MockNuGetFeed feed)
    {
        var f = ShellFixture.Create();
        var settings = f.Shell.Workbench.Settings;
        await settings.SetAsync(ShellHost.PluginSourcesSetting, JsonSerializer.SerializeToElement(new[] { feed.Source }), SettingScope.User, CancellationToken.None);
        await settings.SetAsync(ShellHost.PluginSignatureSetting, "none", SettingScope.User, CancellationToken.None);
        await settings.SetAsync(ShellHost.PluginAutoUpdateSetting, false, SettingScope.User, CancellationToken.None);
        return f;
    }

    [AvaloniaFact]
    public async Task Browse_lists_the_gallery_and_installs_a_plugin_that_loads_at_once_then_Installed_uninstalls_it_at_the_next_start()
    {
        await using var feed = new MockNuGetFeed();
        feed.AddPlugin("contoso.fetcher", "1.0.0", description: "Fetches things.", manifestJson: FetcherManifest.Replace("VERSION", "1.0.0", StringComparison.Ordinal));
        feed.AddPlugin("contoso.other", "2.0.0", description: "Something else.");
        await using var f = await CreateAsync(feed);
        var page = f.Shell.PluginsPage;

        // Browse lists the gallery the first time it shows; Enter searches.
        f.Shell.ShowPluginsPage(PluginsPageViewModel.BrowseTab);
        ShellFixture.Pump();
        var view = Assert.Single(f.Window.GetVisualDescendants().OfType<Views.PluginsPageView>());
        Assert.True(view.BrowseTab.IsChecked);
        await ShellFixture.PumpUntil(() => page.Rows.Count == 2, describe: () => $"{page.Rows.Count} rows, status {page.Status}");
        page.Search = "fetch";
        await page.SearchNowAsync();
        var row = Assert.Single(page.Rows);
        Assert.Equal("contoso.fetcher", row.Id);
        Assert.Equal("1.0.0", row.Version);
        Assert.False(row.HasBadge); // not installed

        // Its details: what it is, and Install with its versions.
        page.Selected = row;
        var details = Assert.IsType<PluginDetailsViewModel>(page.Details);
        Assert.True(details.IsGallery);
        Assert.Equal(["1.0.0"], details.Versions);
        Assert.Equal("Install", details.InstallLabel);
        Assert.True(details.CanInstall);
        Assert.Contains(details.Facts, x => x.Value == "42");
        page.Search = string.Empty;
        await page.SearchNowAsync();
        page.Selected = page.Rows.Single(r => r.Id == "contoso.fetcher");
        details = page.Details!;
        await WriteSnapshotAsync(f, "plugins-browse");

        // Install: the permissions come first, in a dialog.
        details.InstallCommand.Execute(null);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen, seconds: 30);
        Assert.Contains("the network", f.Shell.Dialogs.Message, StringComparison.Ordinal);
        Assert.Contains("aren't enforced", f.Shell.Dialogs.Message, StringComparison.Ordinal);
        f.Shell.Dialogs.Accept();
        PluginEntryViewModel? Fetcher() => page.Rows.SingleOrDefault(r => r.Id == "contoso.fetcher");
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.Plugins.Any(p => p.Id == "contoso.fetcher") && Fetcher()?.BadgeInstalled == true,
            describe: () => $"badge {Fetcher()?.Badge}, status {page.Status}");
        Assert.False(page.Rows.Single(r => r.Id == "contoso.other").HasBadge);
        Assert.Equal(Workbench.Plugins.PluginState.Ready, f.Shell.Plugins.Plugins.Single(p => p.Id == "contoso.fetcher").State);
        Assert.Contains(f.Shell.Workbench.Settings.Descriptors, d => d.Key == "fetcher.url"); // its contributions apply at once
        Assert.Equal("Installed", page.Details!.InstallLabel);
        Assert.False(page.Details.CanInstall);

        // Installed: the user's plugins under their heading; built-in plugins have no Uninstall.
        f.Shell.ShowPluginsPage(PluginsPageViewModel.InstalledTab);
        ShellFixture.Pump();
        Assert.True(view.InstalledTab.IsChecked);
        Assert.True(page.Rows[0].IsHeader);
        Assert.Equal("Installed (1)", page.Rows[0].Name);
        Assert.All(f.Shell.PluginList.Plugins.Where(r => r.Id != "contoso.fetcher"), r => Assert.False(r.CanUninstall, $"{r.Id} can be uninstalled"));
        page.Selected = page.Rows.Single(r => r.Id == "contoso.fetcher");
        details = page.Details!;
        Assert.True(details.IsInstalled);
        Assert.True(details.CanUninstall);
        Assert.True(details.CanToggle);
        Assert.Equal(["• the network"], details.Permissions);
        Assert.Equal(["1 setting"], details.Contributions);
        Assert.Contains(details.Facts, x => x.Value == "Installed from the Plugin Gallery");
        Assert.False(page.HasPending);
        await WriteSnapshotAsync(f, "plugins-installed");

        // Uninstall: at the next start, which the bar above the list and the plugin's details say.
        details.UninstallCommand.Execute(null);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen, seconds: 30);
        f.Shell.Dialogs.Accept();
        await ShellFixture.PumpUntil(() => page.HasPending, describe: () => page.PendingText);
        Assert.Equal("At the next start: Fetcher is uninstalled.", page.PendingText);
        var selected = Assert.IsType<PluginEntryViewModel>(page.Selected); // still selected after the list was rebuilt
        Assert.Equal("contoso.fetcher", selected.Id);
        Assert.True(selected.BadgeWarning);
        Assert.False(page.Details!.CanUninstall);
        Assert.True(page.Details.CanCancelChange);
        Assert.True(page.Details.NoticeIsRestart);
        Assert.True(view.RestartButton.IsEffectivelyVisible);
        await WriteSnapshotAsync(f, "plugins-pending");

        // Cancelled, the change is gone.
        page.Details.CancelChangeCommand.Execute(null);
        await ShellFixture.PumpUntil(() => !page.HasPending, describe: () => page.PendingText);
        Assert.True(page.Details!.CanUninstall);
    }

    [Theory]
    [InlineData(".NET Tests", "N")]
    [InlineData("GitHub", "G")]
    [InlineData("azure tools", "A")]
    [InlineData("3D viewer", "3")]
    [InlineData("…", "")]
    public void A_plugins_avatar_takes_the_first_letter_or_digit_of_its_name(string name, string initial) =>
        Assert.Equal(initial, PluginEntryViewModel.AvatarInitial(name));

    [AvaloniaFact]
    public async Task Updates_lists_the_gallery_plugins_with_newer_versions_and_stages_one_for_the_next_start()
    {
        await using var feed = new MockNuGetFeed();
        feed.AddPlugin("contoso.fetcher", "1.0.0", description: "Fetches things.", manifestJson: FetcherManifest.Replace("VERSION", "1.0.0", StringComparison.Ordinal));
        await using var f = await CreateAsync(feed);
        var page = f.Shell.PluginsPage;
        f.Shell.ShowPluginsPage(PluginsPageViewModel.BrowseTab);
        await ShellFixture.PumpUntil(() => page.Rows.Count == 1, describe: () => $"{page.Rows.Count} rows, status {page.Status}");
        page.Selected = page.Rows[0];
        page.Details!.InstallCommand.Execute(null);
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen, seconds: 30);
        f.Shell.Dialogs.Accept();
        await ShellFixture.PumpUntil(() => f.Shell.Plugins.Plugins.Any(p => p.Id == "contoso.fetcher"));

        feed.AddPlugin("contoso.fetcher", "1.1.0", description: "Fetches things.", manifestJson: FetcherManifest.Replace("VERSION", "1.1.0", StringComparison.Ordinal));
        f.Shell.ShowPluginsPage(PluginsPageViewModel.UpdatesTab);
        ShellFixture.Pump();
        Assert.Equal("Updates", page.UpdatesLabel);
        page.RefreshCommand.Execute(null); // checks for updates
        await ShellFixture.PumpUntil(() => page.Rows.Count == 1, describe: () => $"{page.Rows.Count} rows, status {page.Status}");
        Assert.True(page.HasUpdates);
        Assert.Equal("1", page.UpdatesCount);
        var row = page.Rows[0];
        Assert.Equal("Fetcher", row.Name);
        Assert.Equal("1.0.0", row.Version);
        Assert.True(row.BadgeUpdate);
        page.Selected = row;
        Assert.Equal("Update to 1.1.0", page.Details!.UpdateLabel);
        await WriteSnapshotAsync(f, "plugins-updates");

        page.Details.UpdateCommand.Execute(null);
        await ShellFixture.PumpUntil(() => !page.HasUpdates && page.HasPending, describe: () => $"{page.UpdatesCount} updates, pending {page.PendingText}");
        Assert.Equal("At the next start: Fetcher is updated.", page.PendingText);
        Assert.Empty(page.Rows);
    }

    /// <summary>With <c>CODALUS_UI_SNAPSHOTS</c>, the window's pictures in Classic Light and Dark, for a person to look at.</summary>
    private static async Task WriteSnapshotAsync(ShellFixture f, string name)
    {
        if (Environment.GetEnvironmentVariable("CODALUS_UI_SNAPSHOTS") is not { Length: > 0 } snapshots)
        {
            return;
        }

        Directory.CreateDirectory(snapshots);
        var settings = f.Shell.Workbench.Settings;
        foreach (var theme in new[] { "light", "dark" })
        {
            await settings.SetAsync(Theming.ThemeService.SettingKey, theme, SettingScope.User, CancellationToken.None);
            await ShellFixture.PumpUntil(() => f.Shell.Theme.ActiveTheme == theme);
            ShellFixture.Pump();
            ShellFixture.RenderFrame(f.Window);
            using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(f.Window);
            frame!.Save(Path.Combine(snapshots, $"{name}-{theme}.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        await settings.SetAsync(Theming.ThemeService.SettingKey, (JsonElement?)null, SettingScope.User, CancellationToken.None);
    }
}
