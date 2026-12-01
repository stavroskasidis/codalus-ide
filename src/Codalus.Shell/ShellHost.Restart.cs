using System.Diagnostics;
using System.Text.Json;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Plugins;
using Codalus.Workbench.Settings;

namespace Codalus.Shell;

/// <summary>
/// Restarting the IDE (M23b): File → Restart closes it as usual (asking about unsaved files) and starts it again on the
/// same solution and user-data folder. Turning plugins off and on (<see cref="PluginManager.DisabledSetting"/>) applies
/// at the next start, so the Plugins window offers it.
/// </summary>
public sealed partial class ShellHost
{
    private bool _restartRequested;

    /// <summary>Tests: what starts the restarted IDE, instead of a process.</summary>
    internal Action<ProcessStartInfo>? RestartStarter { get; set; }

    /// <summary>
    /// <c>workbench.uiScale</c> and <c>workbench.titleBar.merged</c> apply when the windowing system starts
    /// (<see cref="Infrastructure.UiScale"/>, <see cref="Infrastructure.MergedTitleBar"/>): a change offers a restart.
    /// </summary>
    private void OfferRestartForStartSettings(object? sender, SettingsChangedEventArgs e)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        if (e.Affects(Infrastructure.UiScale.Setting))
        {
            Infrastructure.Ui.Post(() => _ = OfferRestartAsync(Localizer.Get("msg.uiScale.changed", "The UI scale changes when Codalus IDE starts again.")));
        }

        // Only a change from what this start does: turning it off and on again before a restart offers nothing.
        if (e.Affects(Infrastructure.MergedTitleBar.Setting) && Workbench.Settings.GetBoolean(Infrastructure.MergedTitleBar.Setting, true) != App.MergedTitleBar)
        {
            Infrastructure.Ui.Post(() => _ = OfferRestartAsync(Localizer.Get("msg.titleBar.changed", "The title bar changes when Codalus IDE starts again.")));
        }
    }

    private async Task OfferRestartAsync(string message)
    {
        var restart = Localizer.Get("msg.uiScale.restart", "Restart");
        if (await Workbench.Notifications.Info(message, restart).Result.ConfigureAwait(true) == restart)
        {
            Restart();
        }
    }

    /// <summary>Closes the window; once the IDE has exited, it starts again.</summary>
    public void Restart()
    {
        _restartRequested = true;
        Window?.RequestClose();
    }

    /// <summary>Called last on exit (after the single-instance lock is released): starts the IDE again when <see cref="Restart"/> asked for it.</summary>
    private void RestartIfRequested(string? solution)
    {
        if (!_restartRequested || _restartForUpdate || Environment.ProcessPath is not { } program)
        {
            return;
        }

        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        if (solution is not null)
        {
            start.ArgumentList.Add(solution);
        }

        if (Options.UserDataDir is { } userData)
        {
            start.ArgumentList.Add("--user-data-dir");
            start.ArgumentList.Add(userData);
        }

        foreach (var pluginDir in Options.PluginDirs)
        {
            start.ArgumentList.Add("--plugin-dir");
            start.ArgumentList.Add(pluginDir);
        }

        if (Options.EnableProposedApi)
        {
            start.ArgumentList.Add("--enable-proposed-api");
        }

        if (RestartStarter is { } starter)
        {
            starter(start);
            return;
        }

        try
        {
            using var process = Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Workbench.Log.AppendLine($"[restart] Couldn't start {program}: {ex.Message}");
        }
    }

    /// <summary>Turns a plugin off or back on (<see cref="PluginManager.DisabledSetting"/>); it applies at the next start.</summary>
    public async Task SetPluginTurnedOffAsync(string pluginId, bool off)
    {
        // Each layer's own list, not the merged value (which wrote the workspace's entries into the user's settings): off
        // goes to the user's settings; on takes the plugin out of every layer that turns it off, the workspace's too.
        foreach (var scope in off ? [SettingScope.User] : new[] { SettingScope.User, SettingScope.Workspace })
        {
            var ids = Workbench.Settings.GetLayerValue(PluginManager.DisabledSetting, scope) is { ValueKind: JsonValueKind.Array } current
                ? current.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!).ToList()
                : [];
            var removed = ids.RemoveAll(i => string.Equals(i, pluginId, StringComparison.OrdinalIgnoreCase)) > 0;
            if (off)
            {
                ids.Add(pluginId);
            }
            else if (!removed)
            {
                continue;
            }

            await Workbench.Settings.SetAsync(PluginManager.DisabledSetting, JsonSerializer.SerializeToElement(ids.ToArray(), Docking.ShellJsonContext.Default.StringArray), scope, CancellationToken.None).ConfigureAwait(true);
        }

        PluginList.Refresh();
        var restartNow = Localizer.Get("msg.restart.restartNow", "Restart Now");
        var message = off
            ? Localizer.Format("msg.restart.pluginTurnedOffFromNextStart", "The plugin {0} is turned off from the next start.", pluginId)
            : Localizer.Format("msg.restart.pluginTurnedOnFromNextStart", "The plugin {0} is turned on from the next start.", pluginId);
        if (await Workbench.Notifications.Info(message, restartNow).Result.ConfigureAwait(true) == restartNow)
        {
            Restart();
        }
    }
}
