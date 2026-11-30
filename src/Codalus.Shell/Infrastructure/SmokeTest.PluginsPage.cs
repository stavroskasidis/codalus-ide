using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Infrastructure;

/// <summary>
/// The Plugins page in the shipped app (ADR 0091, 2026-11-30): it opens in the main document group on its Installed tab,
/// lists the built-in plugins under their heading, and shows the selected one's details. Nothing leaves the machine: the
/// Browse tab, which asks the plugin sources, isn't shown. Its picture, taken with the solution open, is the website's <c>plugins.png</c>.
/// </summary>
internal sealed partial class SmokeTest
{
    private const string PluginsPagePlugin = "codalus.dotnettest";

    private async Task PluginsPageStepAsync()
    {
        var page = shell.PluginsPage;
        var wasOpen = shell.Layout.IsVisible(BuiltIns.PluginsWindow);
        var editor = shell.Layout.ActiveDocument;
        shell.ShowPluginsPage(PluginsPageViewModel.InstalledTab);
        await WaitAsync(() => shell.Layout.IsVisible(BuiltIns.PluginsWindow) && page.Rows.Any(r => r.Id == PluginsPagePlugin), "the Plugins page opens on Installed with the built-in plugins").ConfigureAwait(true);
        Check(shell.Layout.ToolWindow(BuiltIns.PluginsWindow)?.Owner is Dock.Model.Controls.IDocumentDock { Id: Docking.LayoutManager.DocumentsId }, "the Plugins page is a tab of the main document group");
        Check(page.Rows.Any(r => r.IsHeader && r.Name.StartsWith(Localizer.Get("plugins.page.builtInGroup", "Built-in"), StringComparison.Ordinal)), "the built-in plugins are under their heading");

        page.Selected = page.Rows.First(r => r.Id == PluginsPagePlugin);
        var details = page.Details;
        Check(details is { IsInstalled: true, CanToggle: true, CanUninstall: false, HasDescription: true, HasContributions: true }, "the selected plugin's details show what it is and what it contributes, with Turn Off and no Uninstall (built-in)");
        Check(page.Selected.Initial == "N", $"a plugin's avatar takes its name's first letter (.NET Tests: N, not {page.Selected.Initial})");
        await RenderedAsync().ConfigureAwait(true);
        Screenshot("smoke-test-plugins.png");

        if (!wasOpen)
        {
            shell.Layout.CloseToolWindow(BuiltIns.PluginsWindow);
        }

        if (editor is not null)
        {
            shell.Layout.OpenDocument(editor, focus: true); // the next steps type in the editor
        }
    }
}
