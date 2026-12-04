using Codalus.Plugins.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Plugins;

namespace Codalus.Shell;

/// <summary>Plugin quick picks and input boxes, shown with the command palette and the dialog host; plugins' dialogs and questions (API 1.6.0), stacked.</summary>
internal sealed class PluginPrompts(ShellHost shell) : IPluginPrompts
{
    public Task<int?> PickAsync(IReadOnlyList<QuickPickItemDto> items, string? placeholder, string source, CancellationToken cancellationToken) =>
        Ui.RunAsync(async () =>
        {
            var entries = items.Select((item, index) => new QuickPickItem(item.Label)
            {
                Detail = item.Description,
                KeyLabel = item.Detail,
                Tag = index,
            }).ToList();
            using var registration = cancellationToken.Register(() => Ui.Post(shell.Palette.Cancel));
            var picked = await shell.Palette.ShowAsync(entries, placeholder ?? Localizer.Format("msg.pluginPrompts.pickAnItem", "{0}: pick an item", source)).ConfigureAwait(true);
            return picked?.Tag as int?;
        }).Unwrap();

    public Task<string?> InputAsync(string title, string? prompt, string? value, string? browse, string source, CancellationToken cancellationToken) =>
        Ui.RunAsync(async () =>
        {
            using var registration = cancellationToken.Register(() => Ui.Post(shell.Dialogs.Cancel));
            Controls.PathKind? kind = browse switch
            {
                "folder" => Controls.PathKind.Folder,
                "file" => Controls.PathKind.File,
                _ => null,
            };
            return await shell.Dialogs.InputAsync(title, prompt ?? source, value ?? string.Empty, browse: kind).ConfigureAwait(true);
        }).Unwrap();

    public Task<ShowDialogResult> ShowDialogAsync(ShowDialogParams dialog, string source, Func<string, Dictionary<string, string>, CancellationToken, Task<bool>> askButton, CancellationToken cancellationToken) =>
        ShowAsync(new PluginDialogViewModel(dialog, source, askButton) { Log = line => shell.Plugins.PluginLog.AppendLine(line) }, cancellationToken);

    public async Task<string?> ShowMessageAsync(ShowMessageParams message, string source, CancellationToken cancellationToken) =>
        (await ShowAsync(new PluginDialogViewModel(message, source), cancellationToken).ConfigureAwait(false)).Button;

    public void CloseDialog(string pluginId, string dialogId) => Ui.Post(() => shell.PluginDialogs.Find(pluginId, dialogId)?.Cancel());

    public Task<string?> PickFolderAsync(string? title, string? folder, CancellationToken cancellationToken) =>
        Ui.RunAsync(() => shell.Window is { } window
            ? window.PickFolderAsync(title ?? Localizer.Get("msg.pluginPrompts.chooseAFolder", "Choose a Folder"), folder)
            : Task.FromResult<string?>(null)).Unwrap();

    /// <summary>Shows a plugin's dialog or question on top of the others; the plugin's token, or its host stopping, cancels it.</summary>
    private Task<ShowDialogResult> ShowAsync(PluginDialogViewModel dialog, CancellationToken cancellationToken) =>
        Ui.RunAsync(async () =>
        {
            using var registration = cancellationToken.Register(() => Ui.Post(dialog.Cancel));
            return await shell.PluginDialogs.ShowAsync(dialog).ConfigureAwait(true);
        }).Unwrap();
}
