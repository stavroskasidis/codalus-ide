using Codalus.Platform;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.Views;
using Codalus.Workbench.Commands;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Updates;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Self-update (M32, ADR 0029): the checks start once the window is interactive; a downloaded update shows a
/// "Restart to update" status bar item (not while debugging or building) and is applied when the IDE exits; What's New
/// opens the release notes once after an update.
/// </summary>
public sealed partial class ShellHost
{
    public const string UpdateStatusItem = "update.status";
    private const string WhatsNewFile = "whats-new.md";
    private readonly HttpClient _updateHttp = new() { Timeout = TimeSpan.FromMinutes(10) };
    /// <summary>The release and the state last announced (M49: a release that needed a runtime and is now available is announced again).</summary>
    private (string Version, UpdateStatus Status)? _notified;
    private bool _restartForUpdate;

    public UpdateService SelfUpdate { get; private set; } = null!;

    /// <summary>How a package install gets a release (tests describe a machine).</summary>
    internal SystemPackageUpdates PackageUpdates { get; set; } = new($"https://github.com/{Infrastructure.Updates.Repository}/releases/download", Infrastructure.Updates.Rid);

    private void InitializeUpdates()
    {
        var (install, backend) = Infrastructure.Updates.Create(_updateHttp, line => Workbench.Log.AppendLine(line));
        SelfUpdate = new UpdateService(install, backend, UpdateModeSetting, () => UpdateChannel(install)) { RuntimeCheck = UpdateRuntimeStatus, BeforeReady = PrefetchComponentsAsync };
        SelfUpdate.StateChanged += (_, state) => Ui.Post(() => ShowUpdateState(state));
        SelfUpdate.Failed += (_, ex) => Workbench.Log.AppendLine($"[update] {ex.Message}");
        Workbench.Context.Changed += (_, key) =>
        {
            if (key is "debugActive" or "buildRunning")
            {
                Ui.Post(() => ShowUpdateState(SelfUpdate.State));
            }
        };
        Workbench.Settings.Changed += (_, e) =>
        {
            if (e.Keys.Contains(UpdateService.ChannelSetting) && !e.Registered.Contains(UpdateService.ChannelSetting))
            {
                _ = SwitchUpdateChannelAsync();
            }
        };
        Workbench.Log.AppendLine($"[update] {install.Version}: {install.Kind}, channel {UpdateChannel(install)}, mode {UpdateModeSetting()}{(install.NeedsAdministrator ? ", needs an administrator to apply" : string.Empty)}");
    }

    /// <summary>Tests: the update UI on a fake backend and install.</summary>
    internal void UseUpdates(InstallInfo install, IUpdateBackend backend)
    {
        _ = SelfUpdate.DisposeAsync().AsTask();
        SelfUpdate = new UpdateService(install, backend, UpdateModeSetting, () => UpdateChannel(install)) { RuntimeCheck = UpdateRuntimeStatus, BeforeReady = PrefetchComponentsAsync };
        SelfUpdate.StateChanged += (_, state) => Ui.Post(() => ShowUpdateState(state));
    }

    /// <summary>Whether a release's runtime (from its signed feed) is installed here (M49, ADR 0080).</summary>
    private Workbench.Setup.ToolStatus UpdateRuntimeStatus(UpdateOffer offer) => EnvironmentCheck.RuntimeStatusFor(offer.Requires);

    private UpdateMode UpdateModeSetting() => Workbench.Settings.GetString(UpdateService.ModeSetting, "auto") switch
    {
        "notify" => UpdateMode.Notify,
        "off" => UpdateMode.Off,
        _ => UpdateMode.Auto,
    };

    private string UpdateChannel(InstallInfo install) =>
        Workbench.Settings.GetString(UpdateService.ChannelSetting, string.Empty) is { Length: > 0 } channel ? channel : install.DefaultChannel;

    /// <summary>Called once the window is interactive: the first check, and What's New after an update.</summary>
    private void StartUpdates()
    {
        SelfUpdate.Start();
        ShowWhatsNewAfterUpdate();
    }

    /// <summary>Help → Check for Updates.</summary>
    public async Task CheckForUpdatesAsync()
    {
        // What was announced before this check: the state change during it announces anything new itself.
        var notifiedBefore = _notified;
        var state = await SelfUpdate.CheckAsync(userInitiated: true, CancellationToken.None).ConfigureAwait(true);
        switch (state.Status)
        {
            case UpdateStatus.Disabled:
                Workbench.Notifications.Info(Localizer.Format("msg.updates.thisIsADevelopmentBuildIt", "This is a development build ({0}): it doesn't update itself.", ShellInfo.Version));
                break;
            case UpdateStatus.UpToDate:
                Workbench.Notifications.Info(Localizer.Format("msg.updates.codalusStudioIsUpToDate", "Codalus IDE {0} is up to date.", ShellInfo.Version));
                break;
            case UpdateStatus.Failed:
                Workbench.Notifications.Warning(Localizer.Format("msg.updates.couldntCheckForUpdates", "Couldn't check for updates: {0}", state.Error));
                break;
            case UpdateStatus.NeedsRuntime when state is { Offer: { } offer, Runtime: { } runtime } && notifiedBefore == (offer.Version, UpdateStatus.NeedsRuntime):
                _ = OfferUpdateNeedingRuntimeAsync(offer, runtime); // asked for, and said by an earlier check: said again (M49)
                break;
        }
    }

    /// <summary>The "Restart to update" item: closes the IDE (asking about unsaved files as usual); it starts again updated.</summary>
    public void RestartToUpdate()
    {
        if (SelfUpdate.State.Status != UpdateStatus.Ready)
        {
            return;
        }

        if (Workbench.Context.GetValue("debugActive") is true || Workbench.Context.GetValue("buildRunning") is true)
        {
            Workbench.Notifications.Info(Localizer.Get("msg.updates.theUpdateWaitsUntilDebuggingOr", "The update waits until debugging or the build is over."));
            return;
        }

        _restartForUpdate = true;
        Window?.RequestClose();
    }

    /// <summary>When the IDE exits: a downloaded update is applied (and the IDE restarted when the user asked for it).</summary>
    private void ApplyUpdateOnExit()
    {
        if (SelfUpdate is null)
        {
            return;
        }

        var arguments = _restartForUpdate && Solutions.Solution?.Path is { } solution ? new[] { solution } : [];
        try
        {
            if (SelfUpdate.ApplyOnExit(_restartForUpdate, arguments))
            {
                Workbench.Log.AppendLine($"[update] Applying {SelfUpdate.State.Offer?.Version} after exit{(_restartForUpdate ? ", then restarting" : string.Empty)}.");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Workbench.Log.AppendLine($"[update] Couldn't start the update: {ex.Message}");
        }
    }

    private void ShowUpdateState(UpdateState state)
    {
        var busy = Workbench.Context.GetValue("debugActive") is true || Workbench.Context.GetValue("buildRunning") is true;
        switch (state)
        {
            case { Status: UpdateStatus.Downloading, Offer: { } offer }:
                Workbench.StatusBar.Set(new StatusBarItem(UpdateStatusItem, Localizer.Format("msg.updates.downloadingStatus", "$(arrow-down) Downloading {0}… {1}%", offer.Version, state.Progress), StatusBarAlignment.Right, 5, ContributionSource.Shell.Id)
                {
                    Tooltip = Localizer.Format("msg.updates.downloadingTooltip", "Codalus IDE {0} is downloading in the background. It is applied when you restart.", offer.Version),
                });
                break;
            case { Status: UpdateStatus.Ready, Offer: { } offer }:
                SaveWhatsNew(offer);
                Workbench.StatusBar.Set(new StatusBarItem(UpdateStatusItem, Localizer.Format("msg.updates.restartToUpdateStatus", "$(refresh) Restart to update ({0})", offer.Version), StatusBarAlignment.Right, 5, ContributionSource.Shell.Id)
                {
                    Command = "update.restart",
                    Tooltip = SelfUpdate.Install.NeedsAdministrator
                        ? Localizer.Format("msg.updates.readyTooltipAdministrator", "Codalus IDE {0} is ready. Restart now, or it is applied when you next close the IDE. macOS asks for an administrator's password to replace the app, this once (an older installer left it owned by the system).", offer.Version)
                        : Localizer.Format("msg.updates.readyTooltip", "Codalus IDE {0} is ready. Restart now, or it is applied when you next close the IDE.", offer.Version),
                    Visible = !busy, // not offered while debugging or building
                });
                break;
            case { Status: UpdateStatus.Available, Offer: { } offer } when _notified != (offer.Version, UpdateStatus.Available):
                _notified = (offer.Version, UpdateStatus.Available);
                _ = OfferUpdateAsync(offer);
                break;
            case { Status: UpdateStatus.NeedsRuntime, Offer: { } offer, Runtime: { } runtime } when _notified != (offer.Version, UpdateStatus.NeedsRuntime):
                _notified = (offer.Version, UpdateStatus.NeedsRuntime);
                Workbench.Log.AppendLine($"[update] {offer.Version} isn't downloaded: {runtime.Detail}");
                _ = OfferUpdateNeedingRuntimeAsync(offer, runtime);
                break;
            case { Status: UpdateStatus.Available or UpdateStatus.Downloading or UpdateStatus.Ready or UpdateStatus.NeedsRuntime }:
                break;
            default:
                Workbench.StatusBar.Remove(UpdateStatusItem);
                break;
        }
    }

    /// <summary>A release the IDE doesn't download itself: notify mode, or a .deb, .rpm or portable install.</summary>
    private async Task OfferUpdateAsync(UpdateOffer offer)
    {
        var download = Localizer.Get("msg.updates.downloadAndRestart", "Download and Restart");
        var notes = Localizer.Get("msg.updates.releaseNotes", "Release Notes");
        var downloadPage = Localizer.Get("msg.updates.downloadPage", "Download Page");
        if (SelfUpdate.Install.Kind == InstallKind.SystemPackage)
        {
            await OfferPackageUpdateAsync(offer, notes, downloadPage).ConfigureAwait(true);
            return;
        }

        var actions = SelfUpdate.Install.Kind == InstallKind.SelfUpdating ? new[] { download, notes } : [downloadPage];
        var choice = await Workbench.Notifications.Info(Localizer.Format("msg.updates.isAvailable", "Codalus IDE {0} is available.", offer.Version), actions).Result.ConfigureAwait(true);
        if (choice == download)
        {
            var state = await SelfUpdate.DownloadAsync(offer, CancellationToken.None).ConfigureAwait(true);
            if (state.Status == UpdateStatus.Ready)
            {
                RestartToUpdate();
            }
        }
        else if ((choice == notes || choice == downloadPage) && offer.ReleasePage is { } page)
        {
            OpenExternalUrl(page);
        }
    }

    /// <summary>
    /// A .deb, .rpm or Arch package install: how it gets the release here (<see cref="SystemPackageUpdates"/>), with the
    /// command to copy. The repository the system has may not have what <c>update.channel</c> offers.
    /// </summary>
    private async Task OfferPackageUpdateAsync(UpdateOffer offer, string notes, string downloadPage)
    {
        var update = await PackageUpdates.PlanAsync(SelfUpdate.Install, offer, CancellationToken.None).ConfigureAwait(true);
        Workbench.Log.AppendLine($"[update] {offer.Version}: {update.Kind}{(update.Command is { } c ? $", {c}" : string.Empty)}");
        var copy = Localizer.Get("msg.updates.copyCommand", "Copy Command");
        var message = update.Kind switch
        {
            SystemPackageUpdateKind.Upgrade => Localizer.Format("msg.updates.runUpgrade", "Codalus IDE {0} is available. To update, run: {1}", offer.Version, update.Command),
            SystemPackageUpdateKind.InstallCommand => Localizer.Format("msg.updates.runInstallCommand", "Codalus IDE {0} is available. To update, run the command that installed it again: {1}", offer.Version, update.Command),
            SystemPackageUpdateKind.Nightly => Localizer.Format("msg.updates.nightlyPackage", "Codalus IDE {0} is available. Your package manager may not have it: the package repositories get a nightly build only with each stable release. Copy Command copies the command that downloads and installs its package.", offer.Version),
            SystemPackageUpdateKind.NoRepository => Localizer.Format("msg.updates.noStableRepository", "Codalus IDE {0} is available. Your package manager doesn't have it: no Codalus repository of stable releases is set up here. Copy Command copies the command that downloads and installs its package.", offer.Version),
            SystemPackageUpdateKind.Downgrade => Localizer.Format("msg.updates.olderPackage", "Codalus IDE {0} is older than this build, so your package manager doesn't upgrade to it. Copy Command copies the command that downloads and installs its package.", offer.Version),
            SystemPackageUpdateKind.NoArchNightly => Localizer.Format("msg.updates.noArchNightly", "Codalus IDE {0} is available, but nightly builds have no Arch Linux package: the install command installs stable releases. The nightly's AppImage, on its download page, runs on Arch Linux and updates itself.", offer.Version),
            _ => Localizer.Format("msg.updates.isAvailable", "Codalus IDE {0} is available.", offer.Version),
        };
        var choice = await Workbench.Notifications.Info(message, update.Command is null ? [downloadPage] : [copy, notes]).Result.ConfigureAwait(true);
        if (choice == copy && update.Command is { } command && Window?.Clipboard is { } clipboard)
        {
            await SafeClipboard.TrySetTextAsync(clipboard, command).ConfigureAwait(true);
        }
        else if ((choice == notes || choice == downloadPage) && offer.ReleasePage is { } page)
        {
            OpenExternalUrl(page);
        }
    }

    /// <summary>
    /// A release whose hosts need a .NET runtime that isn't installed (M49, ADR 0080): it isn't downloaded on its own.
    /// Install .NET runs M37's install flow, then checks again (and downloads); Update Anyway downloads it as it is.
    /// </summary>
    private async Task OfferUpdateNeedingRuntimeAsync(UpdateOffer offer, Workbench.Setup.ToolStatus runtime)
    {
        var install = Localizer.Format("msg.setup.installRuntime", "Install .NET {0}", runtime.WantedChannel);
        var anyway = Localizer.Get("msg.updates.updateAnyway", "Update Anyway");
        var notes = Localizer.Get("msg.updates.releaseNotes", "Release Notes");
        var actions = SelfUpdate.Install.Kind == InstallKind.SelfUpdating ? new[] { install, anyway, notes } : [install, notes];
        var message = Localizer.Format("msg.updates.needsRuntime", "Codalus IDE {0} is available, but it needs the .NET {1} runtime, which isn't installed (found: {2}). Install it first: without it, the updated IDE can't start its helper processes.", offer.Version, runtime.WantedVersion, runtime.Found ?? "none");
        var choice = await Workbench.Notifications.Warning(message, actions).Result.ConfigureAwait(true);
        if (choice == install)
        {
            await InstallToolAsync(runtime, then: () => RecheckAfterRuntimeInstallAsync(offer)).ConfigureAwait(true);
        }
        else if (choice == anyway)
        {
            Workbench.Log.AppendLine($"[update] Downloading {offer.Version} although its runtime isn't installed (the user's choice).");
            if ((await SelfUpdate.DownloadAsync(offer, CancellationToken.None).ConfigureAwait(true)).Status == UpdateStatus.Ready)
            {
                RestartToUpdate();
            }
        }
        else if (choice == notes && offer.ReleasePage is { } page)
        {
            ShellIntegration.OpenUrl(page);
        }
    }

    /// <summary>
    /// After the runtime an offer needed was installed (M49): the check that found it, again. An older release the user
    /// already agreed to switch to (a channel switch to stable) is fetched with the downgrade allowed, as the switch did;
    /// a plain check would never offer it.
    /// </summary>
    internal async Task<UpdateState> RecheckAfterRuntimeInstallAsync(UpdateOffer offer)
    {
        _notified = null;
        return offer.IsDowngrade
            ? await SelfUpdate.SwitchChannelAsync(offer.Channel, _ => Task.FromResult(true), CancellationToken.None).ConfigureAwait(true)
            : await SelfUpdate.CheckAsync(userInitiated: true, CancellationToken.None).ConfigureAwait(true);
    }

    /// <summary>update.channel changed: the newest release of the new channel, after a confirmation if it is older.</summary>
    private async Task SwitchUpdateChannelAsync()
    {
        var channel = UpdateChannel(SelfUpdate.Install);
        var state = await SelfUpdate.SwitchChannelAsync(
            channel,
            offer => Dialogs.ConfirmAsync(
                Localizer.Get("msg.updates.switchToStableReleases", "Switch to stable releases?"),
                Localizer.Format("msg.updates.theNewestStableReleaseIsOlder", "The newest stable release, {0}, is older than this build ({1}). Install it? Settings and open solutions are kept.", offer.Version, ShellInfo.Version),
                Localizer.Format("msg.updates.install", "Install {0}", offer.Version)),
            CancellationToken.None).ConfigureAwait(true);
        if (state.Status == UpdateStatus.Failed)
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.updates.couldntSwitchTo", "Couldn't switch to {0}: {1}", channel, state.Error));
        }
    }

    // ------------------------------------------------------------------ What's New

    /// <summary>
    /// Keeps the downloaded release's notes until the updated IDE shows them (once), and for Help → What's New. The
    /// version they belong to is in a file of its own (the Markdown preview would show a marker comment).
    /// </summary>
    private void SaveWhatsNew(UpdateOffer offer)
    {
        var text = $"# What's new in Codalus IDE {offer.Version}\n\n{offer.Notes ?? "No release notes were published with this version."}\n";
        try
        {
            File.WriteAllText(Path.Combine(Paths.State, WhatsNewFile), text);
            File.WriteAllText(Path.Combine(Paths.State, WhatsNewFile + ".version"), offer.Version);
        }
        catch (IOException ex)
        {
            Workbench.Log.AppendLine($"[update] Couldn't keep the release notes: {ex.Message}");
        }
    }

    private void ShowWhatsNewAfterUpdate()
    {
        var path = Path.Combine(Paths.State, WhatsNewFile);
        var version = Path.Combine(Paths.State, WhatsNewFile + ".version");
        var shown = Path.Combine(Paths.State, WhatsNewFile + ".shown");
        if (File.Exists(path) && File.Exists(version) && File.ReadAllText(version).Trim() == ShellInfo.Version
            && (!File.Exists(shown) || File.ReadAllText(shown).Trim() != ShellInfo.Version))
        {
            File.WriteAllText(shown, ShellInfo.Version);
            ShowWhatsNew();
        }
    }

    /// <summary>Help → What's New: the notes of the last update, in a Markdown preview.</summary>
    public MarkdownPreviewDocument? ShowWhatsNew()
    {
        var path = Path.Combine(Paths.State, WhatsNewFile);
        if (!File.Exists(path))
        {
            Workbench.Notifications.Info(Localizer.Format("msg.updates.noReleaseNotesYetTheyAppear", "No release notes yet: they appear here after the next update. This is Codalus IDE {0}.", ShellInfo.Version));
            return null;
        }

        var model = CodeDocument.ReadOnly(path, "codalus-whatsnew:" + ShellInfo.Version, File.ReadAllText(path), "release notes");
        var preview = new MarkdownPreviewDocument(model, link =>
        {
            if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            {
                OpenExternalUrl(uri);
            }
        })
        { Title = "What's New" };
        Layout.OpenDocument(preview);
        return preview;
    }
}
