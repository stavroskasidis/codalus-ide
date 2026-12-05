using System.Globalization;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Components;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Settings;

namespace Codalus.Shell;

// The parts a package names instead of carrying them (issue #663, ADR 0119): the remote server and hosts for other
// platforms, and the Codalus debugger's bundles for remote Linux machines, Android, iOS and the other builds of this
// machine. Each is downloaded the first time a feature needs it, after one question for all the feature needs.
public sealed partial class ShellHost
{
    /// <summary>The <c>components.download</c> setting: ask before a download, download without asking, or never download.</summary>
    public const string ComponentsDownloadSetting = "components.download";

    private ComponentDownloads? _downloads;

    /// <summary>The parts this install downloads on first use, into the components' cache (the Components window's).</summary>
    public ComponentDownloads Downloads => _downloads ??= new ComponentDownloads(ComponentsCache, ShellInfo.Version) { Consent = AgreeToDownloadAsync };

    /// <summary>The cache the components live in: <c>CODALUS_NODE_CACHE</c>, else the cache folder.</summary>
    internal string ComponentsCache => Environment.GetEnvironmentVariable(NodeCacheVariable) is { Length: > 0 } shared ? shared : Paths.Cache;

    /// <summary>A part's name in a question or a message.</summary>
    internal static string ComponentName(string id) =>
        id == ComponentIds.RemoteHosts ? Localizer.Get("msg.componentDownloads.remoteHosts", "the build, C#, markup and plugin hosts for other platforms")
        : id.StartsWith("server-", StringComparison.Ordinal) ? Localizer.Format("msg.componentDownloads.server", "the remote server for {0}", id["server-".Length..])
        : id.StartsWith("debugger-", StringComparison.Ordinal) ? Localizer.Format("msg.componentDownloads.debugger", "the Codalus debugger for {0}", id["debugger-".Length..])
        : id;

    /// <summary>
    /// The one question before a feature downloads parts (<see cref="ComponentDownloads.Consent"/>): what it is for,
    /// the parts and their size. <c>components.download</c> answers it when it is <c>always</c> or <c>never</c>; Always
    /// Download sets it to <c>always</c>.
    /// </summary>
    private async Task<bool> AgreeToDownloadAsync(IReadOnlyList<ComponentAsset> parts, string purpose, CancellationToken cancellationToken)
    {
        switch (Workbench.Settings.GetString(ComponentsDownloadSetting, "ask"))
        {
            case "always":
                return true;
            case "never":
                return false;
        }

        var size = Math.Max(1, parts.Sum(p => p.Size) / (1024 * 1024));
        var names = string.Join(", ", parts.Select(p => ComponentName(p.Id)));
        var download = Localizer.Get("msg.componentDownloads.download", "Download");
        var always = Localizer.Get("msg.componentDownloads.alwaysDownload", "Always Download");
        var cancel = Localizer.Get("msg.componentDownloads.cancel", "Cancel");
        var answer = await Dialogs.ShowAsync(new ViewModels.DialogRequest(
            Localizer.Get("msg.componentDownloads.title", "Download Components"),
            Localizer.Format("msg.componentDownloads.question", "{0} needs {1} ({2} MB), which this installation downloads once from its release. Download now?\n\nTools → Components lists them, and imports them on a machine without internet access.", purpose, names, size.ToString(CultureInfo.InvariantCulture)),
            [download, always, cancel])).ConfigureAwait(false);
        if (answer.Button == always)
        {
            await Workbench.Settings.SetAsync(ComponentsDownloadSetting, "always", SettingScope.User, cancellationToken).ConfigureAwait(false);
            return true;
        }

        return answer.Button == download;
    }

    /// <summary>
    /// Before an update is offered for a restart (ADR 0119): the new version's builds of the parts downloaded for this
    /// one, read from the update's own package (checked against the signed feed), so the updated IDE starts with them.
    /// Asks nothing: they were agreed to. A part that can't be had now is downloaded at its first use after the update.
    /// </summary>
    private async Task PrefetchComponentsAsync(Workbench.Updates.UpdateOffer offer, Workbench.Updates.IUpdateBackend backend, CancellationToken cancellationToken)
    {
        if (Downloads.InstalledIds().Count == 0 || backend.DownloadedPackage(offer) is not { } package)
        {
            return;
        }

        try
        {
            var next = await Task.Run(() => ComponentDownloads.ReadIndexFromPackage(package), cancellationToken).ConfigureAwait(false);
            using var downloads = new ComponentDownloads(ComponentsCache, offer.Version);
            var done = await downloads.PrefetchAsync(next, InstalledIdsOf(next), new Progress<string>(line => Workbench.Log.AppendLine($"[update] {line}")), cancellationToken).ConfigureAwait(false);
            if (done.Count > 0)
            {
                Workbench.Log.AppendLine($"[update] {offer.Version}'s components are downloaded: {string.Join(", ", done)}");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Workbench.Log.AppendLine($"[update] {offer.Version}'s components weren't downloaded, so they are at their first use: {ex.Message}");
        }
    }

    /// <summary>The ids of <paramref name="next"/>'s parts that are downloaded for this version.</summary>
    private IReadOnlyList<string> InstalledIdsOf(IReadOnlyList<ComponentAsset> next)
    {
        var installed = Downloads.InstalledIds();
        return [.. next.Select(c => c.Id).Where(id => installed.Contains(id, StringComparer.Ordinal))];
    }

    /// <summary>
    /// Removes the parts downloaded for older versions (an update downloads the new version's before its restart, ADR
    /// 0119), off the UI thread.
    /// </summary>
    private void RemoveOlderComponents() => _ = Task.Run(() =>
    {
        try
        {
            foreach (var folder in Downloads.RemoveOlderVersions())
            {
                Workbench.Log.AppendLine($"[components] removed {folder}, an older version's");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Workbench.Log.AppendLine($"[components] couldn't remove older versions' parts: {ex.Message}");
        }
    });
}
