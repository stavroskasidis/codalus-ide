using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Codalus.Plugins.Protocol;
using Codalus.Shell.Controls;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Components;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Menus;
using Codalus.Workbench.Node;
using Codalus.Workbench.ToolWindows;

namespace Codalus.Shell;

/// <summary>
/// The Components window (M22d): what Codalus IDE downloads on demand, with version, size and licence, to install
/// ahead, remove, or carry to an air-gapped machine as an offline layout. A declarative view.
/// </summary>
public sealed partial class ShellHost
{
    public const string ComponentsWindow = "components";

    private ComponentCatalog? _components;
    private IReadOnlyList<ComponentStatus> _componentStatus = [];
    private int _selectedComponent = -1;
    private string? _componentsMessage;
    private Action? _componentsChanged;

    public sealed class ComponentsContent
    {
        internal ComponentsContent(ShellHost shell) => Shell = shell;

        internal ShellHost Shell { get; }
    }

    private ComponentsContent? _componentsContent;

    private ComponentsContent ComponentsPage() => _componentsContent ??= new ComponentsContent(this);

    /// <summary>The catalog: the components under the node cache (<c>CODALUS_NODE_CACHE</c>, else the cache folder).</summary>
    internal ComponentCatalog Components => _components ??= CreateComponents();

    private ComponentCatalog CreateComponents()
    {
        var cache = Environment.GetEnvironmentVariable(NodeCacheVariable) is { Length: > 0 } shared ? shared : Paths.Cache;
        string Relative(string folder) => Path.GetRelativePath(cache, folder);
        var components = new List<Component>
        {
            new()
            {
                Id = "node", Name = "Node.js", Version = NodeRuntime.Version, License = "MIT",
                Description = Localizer.Get("msg.components.nodeDescription", "Runs the web language servers, ESLint, Prettier and the browser debugger."),
                Folders = () => [Relative(Node.Folder)], IsInstalled = () => Node.IsInstalled, Install = Node.EnsureAsync,
            },
            new()
            {
                Id = "js-debug", Name = "vscode-js-debug", Version = JsDebug.Version, License = "MIT",
                Description = Localizer.Get("msg.components.jsDebugDescription", "Debugs JavaScript and Blazor WebAssembly in the browser."),
                Folders = () => [Relative(JsDebug.Folder)], IsInstalled = () => JsDebug.IsInstalled, Install = JsDebug.EnsureAsync,
            },
            new()
            {
                Id = "fsharp", Name = Localizer.Get("msg.components.fSharpLanguageService", "F# language service"), Version = $"{Codalus.Workbench.FSharp.FSharpTools.FsAutoCompleteVersion}, {Codalus.Workbench.FSharp.FSharpTools.FantomasVersion}", License = "Apache-2.0",
                Description = Localizer.Get("msg.components.fSharpDescription", "F# editing and formatting (FsAutoComplete and Fantomas, installed with dotnet tool install)."),
                Folders = () => [Relative(FSharp.FsAutoCompleteFolder), Relative(FSharp.FantomasFolder)], IsInstalled = () => FSharp.IsInstalled, Install = FSharp.EnsureAsync,
            },
            new()
            {
                Id = "netcoredbg-remote", Name = Localizer.Get("msg.components.netcoredbgForRemoteTargets", "netcoredbg for remote targets"), Version = Codalus.Workbench.Debugging.Remote.RemoteDebuggers.Version, License = "MIT",
                Description = Localizer.Get("msg.components.netcoredbgRemoteDescription", "Copied to SSH machines, containers and WSL to debug there (one download per platform, on first use)."),
                Folders = () => [Path.Combine("netcoredbg", Codalus.Workbench.Debugging.Remote.RemoteDebuggers.Version)],
                IsInstalled = () => Directory.Exists(Path.Combine(cache, "netcoredbg", Codalus.Workbench.Debugging.Remote.RemoteDebuggers.Version)),
            },
            new()
            {
                Id = "icon-themes", Name = Localizer.Get("msg.components.convertedIconThemes", "Converted icon themes"), License = Localizer.Get("msg.components.eachThemesOwn", "Each theme's own"),
                Description = Localizer.Get("msg.components.iconThemesDescription", "Plugins' SVG file icons, converted once into the IDE's vector drawings."),
                Folders = () => [Relative(Path.Combine(Paths.Cache, "icon-themes"))],
                IsInstalled = () => Directory.Exists(Path.Combine(Paths.Cache, "icon-themes")),
            },
        };

        // The Codalus debugger's other builds (M58b, ADR 0094), each where it is of use.
        if (OperatingSystem.IsMacOS() && System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64)
        {
            components.Add(new()
            {
                Id = "codalus-debugger-osx-x64", Name = Localizer.Get("msg.components.codalusDebuggerForX64", "Codalus debugger for x64 programs"), Version = ShellInfo.Version, License = "MIT",
                Description = Localizer.Get("msg.components.codalusDebuggerX64Description", "On Apple silicon, debugs the programs that run as x64 under Rosetta 2 (.NET 5 and earlier). Downloaded from this version's release the first time one is debugged."),
                Folders = () => [DebuggerBundles.RelativeFolder(Codalus.Workbench.Debugging.DebuggerComponents.X64OnAppleSilicon)],
                IsInstalled = () => DebuggerBundles.Installed(Codalus.Workbench.Debugging.DebuggerComponents.X64OnAppleSilicon) is not null,
                Install = DebuggerBundles.Available.Any(c => c.Platform == Codalus.Workbench.Debugging.DebuggerComponents.X64OnAppleSilicon)
                    ? (progress, ct) => DebuggerBundles.EnsureAsync(Codalus.Workbench.Debugging.DebuggerComponents.X64OnAppleSilicon, progress, ct)
                    : null,
            });
        }

        if (OperatingSystem.IsWindows())
        {
            components.Add(new()
            {
                Id = "codalus-debugger-win-x86", Name = Localizer.Get("msg.components.codalusDebuggerForX86", "Codalus debugger for 32-bit .NET Framework programs"), Version = ShellInfo.Version, License = "MIT",
                Description = Localizer.Get("msg.components.codalusDebuggerX86Description", "On Windows, debugs .NET Framework programs built for x86 or with Prefer32Bit. Downloaded from this version's release the first time one is debugged."),
                Folders = () => [DebuggerBundles.RelativeFolder(Codalus.Workbench.Debugging.DebuggerComponents.X86OnWindows)],
                IsInstalled = () => DebuggerBundles.Installed(Codalus.Workbench.Debugging.DebuggerComponents.X86OnWindows) is not null,
                Install = DebuggerBundles.Available.Any(c => c.Platform == Codalus.Workbench.Debugging.DebuggerComponents.X86OnWindows)
                    ? (progress, ct) => DebuggerBundles.EnsureAsync(Codalus.Workbench.Debugging.DebuggerComponents.X86OnWindows, progress, ct)
                    : null,
            });
        }
        if (WebServers.IsAvailable)
        {
            components.Insert(1, new Component
            {
                Id = "web-language-servers", Name = Localizer.Get("msg.components.webLanguageServers", "Web language servers"), Version = Path.GetFileName(WebServers.Folder), License = "MIT and Apache-2.0",
                Description = Localizer.Get("msg.components.webLanguageServersDescription", "HTML, CSS, JavaScript and TypeScript editing, and ESLint (vscode-langservers-extracted, typescript-language-server)."),
                Folders = () => [Relative(WebServers.Folder)], IsInstalled = () => WebServers.IsInstalled, Install = WebServers.EnsureAsync,
            });
        }

        return new ComponentCatalog(cache, components);
    }

    private void InitializeComponentsPage()
    {
        Workbench.ToolWindows.Register(new ToolWindowDescriptor(ComponentsWindow, "Components", ToolWindowLocation.Document, ToolWindowKind.BuiltIn, ContributionSource.Shell) { Icon = "package" });
        Workbench.Commands.Register(
            new CommandDescriptor("components.show", "Components…", ContributionSource.Shell) { Category = "Tools" },
            (_, _) =>
            {
                Ui.Post(() => Layout.ShowToolWindow(ComponentsWindow, focus: true));
                return Task.FromResult<JsonElement?>(null);
            });
        Workbench.Menus.Add([new MenuItemRule(MenuLocations.MenuBar("tools"), "components.show", ContributionSource.Shell) { Group = "plugins", Order = 101 }]);
    }

    /// <summary>Reads each component's state (folder sizes: off the UI thread), then redraws.</summary>
    internal async Task RefreshComponentsAsync()
    {
        var catalog = Components;
        _componentStatus = await Task.Run(catalog.Status).ConfigureAwait(true);
        _componentsChanged?.Invoke();
    }

    internal ViewNodeDto ComponentsRoot()
    {
        static string Size(long bytes) => bytes == 0 ? "" : bytes >= 1 << 20 ? $"{bytes / (1024.0 * 1024):0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";
        var children = new List<ViewNodeDto>
        {
            new("text") { Text = Localizer.Format("msg.components.downloadedInto", "Downloaded when a feature first needs them, into {0}.", Components.CacheFolder), Style = "muted" },
            new("table")
            {
                Id = "components",
                Columns = [Localizer.Get("msg.components.component", "Component"), Localizer.Get("msg.components.version", "Version"), Localizer.Get("msg.components.status", "Status"), Localizer.Get("msg.components.size", "Size"), Localizer.Get("msg.components.licence", "Licence")],
                Rows = [.. _componentStatus.Select(s => new[]
                {
                    s.Component.Name, s.Component.Version ?? string.Empty, s.Installed ? Localizer.Get("msg.components.installed", "installed") : Localizer.Get("msg.components.notDownloaded", "not downloaded"), Size(s.Size), s.Component.License,
                })],
            },
        };
        if (_selectedComponent >= 0 && _selectedComponent < _componentStatus.Count)
        {
            var selected = _componentStatus[_selectedComponent];
            children.Add(new ViewNodeDto("text") { Text = selected.Component.Description });
            children.Add(new ViewNodeDto("toolbar")
            {
                Children =
                [
                    new ViewNodeDto("button") { Id = "install", Text = Localizer.Get("msg.components.downloadNow", "Download Now"), Disabled = selected.Installed || selected.Component.Install is null },
                    new ViewNodeDto("button") { Id = "remove", Text = Localizer.Get("msg.components.removeAction", "Remove"), Disabled = !selected.Installed },
                ],
            });
        }

        children.Add(new ViewNodeDto("separator"));
        children.Add(new ViewNodeDto("text") { Text = Localizer.Get("msg.components.offlineLayout", "Offline layout"), Style = "heading" });
        children.Add(new ViewNodeDto("text") { Text = Localizer.Get("msg.components.offlineLayoutDescription", "Export the downloaded components to a folder, and import it on a machine without internet access: features find them there and download nothing."), Style = "muted" });
        children.Add(new ViewNodeDto("toolbar")
        {
            Children =
            [
                new ViewNodeDto("button") { Id = "export", Text = Localizer.Get("msg.components.exportOfflineLayout", "Export Offline Layout…") },
                new ViewNodeDto("button") { Id = "import", Text = Localizer.Get("msg.components.importOfflineLayout", "Import Offline Layout…") },
                new ViewNodeDto("button") { Id = "refresh", Text = Localizer.Get("msg.components.refresh", "Refresh") },
            ],
        });
        if (_componentsMessage is { } message)
        {
            children.Add(new ViewNodeDto("text") { Text = message, Style = "muted" });
        }

        return new ViewNodeDto("stack") { Children = [.. children] };
    }

    /// <summary>What the user did in the window. <paramref name="folder"/> stands in for the folder picker (tests).</summary>
    internal async Task OnComponentsEventAsync(string id, string kind, int? row, string? folder = null)
    {
        switch (id, kind)
        {
            case ("components", "select" or "activate"):
                _selectedComponent = row ?? -1;
                break;
            case ("install", "click") when _selectedComponent >= 0 && _selectedComponent < _componentStatus.Count && _componentStatus[_selectedComponent].Component.Install is { } install:
                var name = _componentStatus[_selectedComponent].Component.Name;
                var task = Workbench.Progress.Begin(Localizer.Format("msg.components.downloading", "Downloading {0}", name), "components");
                try
                {
                    await Task.Run(() => install(new Progress<string>(m => task.Report(m, null)), CancellationToken.None)).ConfigureAwait(true);
                    _componentsMessage = Localizer.Format("msg.components.isInstalled", "{0} is installed.", name);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException or InvalidDataException)
                {
                    _componentsMessage = Localizer.Format("msg.components.couldntBeDownloaded", "{0} couldn't be downloaded: {1}", name, ex.Message);
                }
                finally
                {
                    task.End();
                }

                await RefreshComponentsAsync().ConfigureAwait(true);
                return;
            case ("remove", "click") when _selectedComponent >= 0 && _selectedComponent < _componentStatus.Count:
                var component = _componentStatus[_selectedComponent].Component;
                if (!await Dialogs.ConfirmAsync(Localizer.Format("msg.components.remove", "Remove {0}?", component.Name), Localizer.Get("msg.components.itIsDownloadedAgainWhenNeeded", "It is downloaded again when a feature needs it."), Localizer.Get("msg.components.removeAction", "Remove"), danger: true).ConfigureAwait(true))
                {
                    return;
                }

                try
                {
                    Components.Remove(component);
                    _componentsMessage = Localizer.Format("msg.components.isRemoved", "{0} is removed.", component.Name);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _componentsMessage = Localizer.Format("msg.components.isInUse", "{0} is in use: {1}", component.Name, ex.Message);
                }

                await RefreshComponentsAsync().ConfigureAwait(true);
                return;
            case ("export", "click"):
                if ((folder ?? (Window is { } exportWindow ? await exportWindow.PickFolderAsync(Localizer.Get("msg.components.exportAnOfflineLayout", "Export an Offline Layout")).ConfigureAwait(true) : null)) is { } target)
                {
                    var exported = await Task.Run(() => Components.Export(target)).ConfigureAwait(true);
                    _componentsMessage = exported.Count == 0 ? Localizer.Get("msg.components.nothingDownloadedLayoutEmpty", "Nothing is downloaded yet, so the layout is empty.") : Localizer.Format("msg.components.exportedTo", "Exported {0} to {1}.", string.Join(", ", exported.Select(e => e.Id)), target);
                }

                break;
            case ("import", "click"):
                if ((folder ?? (Window is { } importWindow ? await importWindow.PickFolderAsync(Localizer.Get("msg.components.importAnOfflineLayout", "Import an Offline Layout")).ConfigureAwait(true) : null)) is { } layout)
                {
                    try
                    {
                        var imported = await Task.Run(() => Components.Import(layout)).ConfigureAwait(true);
                        _componentsMessage = imported.Count == 0 ? Localizer.Get("msg.components.layoutHasNothingNeeded", "The layout has nothing this version needs that isn't here already.") : Localizer.Format("msg.components.imported", "Imported {0}.", string.Join(", ", imported));
                    }
                    catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException)
                    {
                        _componentsMessage = ex.Message;
                    }

                    await RefreshComponentsAsync().ConfigureAwait(true);
                    return;
                }

                break;
            case ("refresh", "click"):
                await RefreshComponentsAsync().ConfigureAwait(true);
                return;
            default:
                return;
        }

        _componentsChanged?.Invoke();
    }

    internal sealed class ComponentsView : UserControl
    {
        private readonly DeclarativeView _view = new();

        public ComponentsView(ShellHost shell)
        {
            Content = new ScrollViewer { Content = _view };
            shell._componentsChanged = () => _view.Root = shell.ComponentsRoot();
            _view.Raised += (id, kind, value, row) => _ = shell.OnComponentsEventAsync(id, kind, row);
            _view.Root = shell.ComponentsRoot();
            _ = shell.RefreshComponentsAsync();
        }

        public DeclarativeView View => _view;
    }
}
