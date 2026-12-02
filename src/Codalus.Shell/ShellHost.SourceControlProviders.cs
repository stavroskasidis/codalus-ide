using Avalonia.Controls;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Menus;
using Codalus.Workbench.ToolWindows;

namespace Codalus.Shell;

/// <summary>
/// Plugins' source control providers (plugin API 1.0, M22a): the Source Control Providers window shows each one's
/// groups of files and its commit box, rendered as a declarative view; opening a file compares it with the provider's
/// original. Git stays built in, in Git Changes. Since plugin API 1.3.0 a file's menu is the location
/// <c>sourceControl/resource</c>, which plugins contribute to.
/// </summary>
public sealed partial class ShellHost
{
    public const string SourceControlProvidersWindow = "scm.providers";

    private readonly Dictionary<string, string> _scmMessages = new(StringComparer.Ordinal);

    /// <summary>The window's content (one per window).</summary>
    public sealed class SourceControlProvidersContent
    {
        internal SourceControlProvidersContent(ShellHost shell) => Shell = shell;

        internal ShellHost Shell { get; }
    }

    private SourceControlProvidersContent? _scmContent;

    private void InitializeSourceControlProviders()
    {
        Workbench.ToolWindows.Register(new ToolWindowDescriptor(SourceControlProvidersWindow, "Source Control Providers", ToolWindowLocation.Right, ToolWindowKind.BuiltIn, ContributionSource.Shell) { Icon = "branch" });

        // For plugins (API 1.4.0): a provider's file compared with its original, as opening it in the window does, so a
        // plugin's own window (TFVC's Pending Changes) can show it.
        Workbench.Commands.Register(
            new CommandDescriptor(OpenSourceControlChangeCommand, "Compare with Original", ContributionSource.Shell) { ShowInPalette = false },
            async (args, _) =>
            {
                if (args.Count < 2 || args[0].ValueKind != System.Text.Json.JsonValueKind.String || args[1].ValueKind != System.Text.Json.JsonValueKind.String)
                {
                    throw new ArgumentException($"{OpenSourceControlChangeCommand} expects the provider's id and the file's path.");
                }

                var (providerId, path) = (args[0].GetString()!, args[1].GetString()!);
                var provider = Plugins.SourceControls.FirstOrDefault(p => p.Id == providerId)
                    ?? throw new ArgumentException($"No source control provider '{providerId}' is registered.");
                await Ui.RunAsync(() => OpenSourceControlDiffAsync(provider, path)).ConfigureAwait(false);
                return null;
            });

        // For plugins (API 1.5.0): any two texts, a shelved file against the version it was shelved from.
        Workbench.Commands.Register(
            new CommandDescriptor(OpenTextDiffCommand, "Compare Two Versions", ContributionSource.Shell) { ShowInPalette = false },
            async (args, _) =>
            {
                if (args.Count < 5 || args.Take(5).Any(a => a.ValueKind != System.Text.Json.JsonValueKind.String))
                {
                    throw new ArgumentException($"{OpenTextDiffCommand} expects the file's path, the left side's title and text, and the right side's title and text.");
                }

                var (path, leftTitle, left, rightTitle, right) = (args[0].GetString()!, args[1].GetString()!, args[2].GetString()!, args[3].GetString()!, args[4].GetString()!);
                await Ui.RunAsync(() => OpenTextDiffAsync(path, leftTitle, left, rightTitle, right)).ConfigureAwait(false);
                return null;
            });
    }

    /// <summary>Two texts of a file, from a plugin, compared (<c>workbench.openDiff</c>).</summary>
    public async Task OpenTextDiffAsync(string path, string leftTitle, string left, string rightTitle, string right)
    {
        var viewModel = new DiffViewModel(path, $"text:{path}|{leftTitle}|{rightTitle}", leftTitle, () => Task.FromResult(left), rightTitle, () => Task.FromResult(right));
        var document = NewDiffDocument(viewModel);
        await document.ViewModel.LoadAsync().ConfigureAwait(true);
        Layout.OpenDocument(document, focus: true);
    }

    /// <summary>
    /// Opens two texts a plugin gives in the diff (plugin API 1.5.0): the file they're versions of (it names the document
    /// and picks the colors), the left side's title and text, then the right side's.
    /// </summary>
    public const string OpenTextDiffCommand = "workbench.openDiff";

    /// <summary>Opens a provider's file compared with its original: the provider's id, then the path (plugin API 1.4.0).</summary>
    public const string OpenSourceControlChangeCommand = "sourceControl.openChange";

    private SourceControlProvidersContent SourceControlProviders() => _scmContent ??= new SourceControlProvidersContent(this);

    /// <summary>The providers as a declarative view: each one's status, commit box and groups.</summary>
    internal ViewNodeDto SourceControlView()
    {
        var providers = Plugins.SourceControls;
        if (providers.Count == 0)
        {
            return new ViewNodeDto("stack") { Children = [new ViewNodeDto("text") { Text = Localizer.Get("msg.sourceControlProviders.noProvider", "No plugin provides source control here. Git is in Git Changes."), Style = "muted" }] };
        }

        var children = new List<ViewNodeDto>();
        foreach (var provider in providers)
        {
            children.Add(new ViewNodeDto("text") { Text = provider.Label, Style = "heading" });
            children.Add(new ViewNodeDto("text") { Text = provider.Status is { Length: > 0 } status ? $"{provider.Root} · {status}" : provider.Root, Style = "muted" });
            children.Add(new ViewNodeDto("stack")
            {
                Orientation = "horizontal",
                Children =
                [
                    new ViewNodeDto("textbox") { Id = "message:" + provider.Id, Value = _scmMessages.GetValueOrDefault(provider.Id), Placeholder = provider.InputPlaceholder ?? Localizer.Get("msg.sourceControlProviders.message", "Message") },
                    new ViewNodeDto("button") { Id = "accept:" + provider.Id, Text = provider.AcceptLabel ?? Localizer.Get("msg.sourceControlProviders.commit", "Commit"), Style = "primary" },
                ],
            });
            foreach (var group in provider.Groups)
            {
                children.Add(new ViewNodeDto("text") { Text = $"{group.Label} ({group.Resources.Length})" });
                children.Add(new ViewNodeDto("table")
                {
                    Id = $"group:{provider.Id}:{group.Id}",
                    Columns = ["", Localizer.Get("msg.sourceControlProviders.file", "File")],
                    Rows = [.. group.Resources.Select(r => new[] { r.Status, Path.GetRelativePath(provider.Root, r.Path) })],
                });
            }

            children.Add(new ViewNodeDto("separator"));
        }

        return new ViewNodeDto("stack") { Children = [.. children] };
    }

    /// <summary>What the user did in the window: the commit box, the commit button, opening a file.</summary>
    internal async Task OnSourceControlEventAsync(string id, string kind, string? value, int? row)
    {
        var parts = id.Split(':');
        switch (parts[0], kind)
        {
            case ("message", "change"):
                _scmMessages[parts[1]] = value ?? string.Empty;
                break;
            case ("accept", "click"):
                var message = _scmMessages.GetValueOrDefault(parts[1]) ?? string.Empty;
                if (message.Trim().Length == 0)
                {
                    StatusBar.ShowMessage(Localizer.Get("msg.sourceControlProviders.enterAMessageFirst", "Enter a message first."), TimeSpan.FromSeconds(4));
                    return;
                }

                try
                {
                    await Plugins.AcceptSourceControlAsync(parts[1], message, CancellationToken.None).ConfigureAwait(true);
                    _scmMessages.Remove(parts[1]);
                    _scmViewChanged?.Invoke();
                }
                catch (Exception ex) when (ex is InvalidOperationException or Codalus.Rpc.JsonRpcRemoteException or Codalus.Rpc.JsonRpcConnectionLostException)
                {
                    Workbench.Notifications.Error(Localizer.Format("msg.sourceControlProviders.theCommitFailed", "The commit failed: {0}", ex.Message));
                }

                break;
            case ("group", "activate") when row is { } index && parts.Length >= 3:
                var provider = Plugins.SourceControls.FirstOrDefault(p => p.Id == parts[1]);
                if (provider?.Groups.FirstOrDefault(g => g.Id == string.Join(':', parts[2..]))?.Resources is { } resources && index < resources.Length)
                {
                    await OpenSourceControlDiffAsync(provider, resources[index].Path).ConfigureAwait(true);
                }

                break;
        }
    }

    private Action? _scmViewChanged;

    /// <summary>A file the window lists: its provider, group and row, from a group table's id (<c>group:provider:group</c>).</summary>
    internal (Workbench.Plugins.SourceControlInfo Provider, ScmGroupDto Group, ScmResourceDto Resource)? SourceControlResourceAt(string tableId, int row)
    {
        var parts = tableId.Split(':');
        if (parts.Length < 3 || parts[0] != "group" || row < 0)
        {
            return null;
        }

        var provider = Plugins.SourceControls.FirstOrDefault(p => p.Id == parts[1]);
        var group = provider?.Groups.FirstOrDefault(g => g.Id == string.Join(':', parts[2..]));
        return provider is not null && group is not null && row < group.Resources.Length ? (provider, group, group.Resources[row]) : null;
    }

    /// <summary>
    /// The context <c>sourceControl/resource</c>'s when-clauses read for a file (plugin API 1.3.0): the global context with
    /// the provider's id, the group's id and the file's status.
    /// </summary>
    internal Workbench.Context.IContextKeyReader SourceControlResourceScope(string provider, string group, string status)
    {
        var menuContext = new MenuContext();
        menuContext.Set("scmProvider", provider);
        menuContext.Set("scmResourceGroup", group);
        menuContext.Set("scmResourceStatus", status);
        return Workbench.Context.With(menuContext.Keys);
    }

    /// <summary>The visible entries of a file's menu (tests).</summary>
    internal IReadOnlyList<Workbench.Menus.MenuItem> SourceControlResourceMenuItems(string tableId, int row) =>
        SourceControlResourceAt(tableId, row) is var (provider, group, resource)
            ? Workbench.Menus.GetItems(MenuLocations.SourceControlResource, SourceControlResourceScope(provider.Id, group.Id, resource.Status))
            : [];

    /// <summary>
    /// A file's menu from <c>sourceControl/resource</c> (plugin API 1.3.0). Its commands get the file's path, its group's
    /// id and the provider's id. Null when no entry applies.
    /// </summary>
    internal ContextMenu? SourceControlResourceMenu(string tableId, int row)
    {
        if (SourceControlResourceAt(tableId, row) is not var (provider, group, resource))
        {
            return null;
        }

        var scope = SourceControlResourceScope(provider.Id, group.Id, resource.Status);
        var args = SourceControlResourceArguments(provider.Id, group.Id, resource.Path);
        return MenuBuilder.Context(this, MenuLocations.SourceControlResource, new MenuBuilder.MenuShape(c => new RelayCommand(() => _ = RunAsync(c, args, scope)))
        {
            Scope = scope,
        });
    }

    /// <summary>A <c>sourceControl/resource</c> command's arguments: the file's path, its group's id and the provider's id.</summary>
    internal static System.Text.Json.JsonElement[] SourceControlResourceArguments(string provider, string group, string path) =>
    [
        System.Text.Json.JsonSerializer.SerializeToElement(path, Docking.ShellJsonContext.Default.String),
        System.Text.Json.JsonSerializer.SerializeToElement(group, Docking.ShellJsonContext.Default.String),
        System.Text.Json.JsonSerializer.SerializeToElement(provider, Docking.ShellJsonContext.Default.String),
    ];

    /// <summary>Compares the file with the provider's original (an empty one for a new file).</summary>
    public async Task OpenSourceControlDiffAsync(Workbench.Plugins.SourceControlInfo provider, string path)
    {
        var name = Path.GetFileName(path);
        var viewModel = new DiffViewModel(path, $"scm:{provider.Id}:{path}", $"{name} ({provider.Label})",
            async () => await Plugins.GetSourceControlOriginalAsync(provider.Id, path, CancellationToken.None).ConfigureAwait(false) ?? string.Empty,
            name, async () => File.Exists(path) ? await File.ReadAllTextAsync(path).ConfigureAwait(false) : string.Empty);
        var document = NewDiffDocument(viewModel);
        await document.ViewModel.LoadAsync().ConfigureAwait(true);
        Layout.OpenDocument(document, focus: true);
    }

    /// <summary>The window: a declarative view rebuilt when a provider changes.</summary>
    internal sealed class SourceControlProvidersView : UserControl
    {
        private readonly DeclarativeView _view = new();

        public SourceControlProvidersView(ShellHost shell)
        {
            Content = _view;
            void Refresh() => Ui.Post(() => _view.Root = shell.SourceControlView());
            shell.Plugins.SourceControlsChanged += (_, _) => Refresh();
            shell._scmViewChanged = Refresh;
            _view.Raised += (id, kind, value, row) => _ = shell.OnSourceControlEventAsync(id, kind, value, row);
            _view.RowMenu = (table, rows) => shell.SourceControlResourceMenu(table, rows[0]); // a file's menu, sourceControl/resource (plugin API 1.3.0)
            _view.Root = shell.SourceControlView();
        }

        /// <summary>The renderer (tests).</summary>
        public DeclarativeView View => _view;
    }
}
