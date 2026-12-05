using System.Diagnostics;
using System.Globalization;
using Codalus.Debugging;
using Codalus.LanguageServices.Client;
using Codalus.Platform;
using Codalus.Rpc;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Build;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.Debugging.Remote;
using Codalus.Workbench.FileSystem;
using Codalus.Workbench.Languages;
using Codalus.Workbench.Notifications;
using Codalus.Workbench.Output;
using Codalus.Workbench.Plugins;
using Codalus.Workbench.Projects;
using Codalus.Workbench.Remote;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Terminal;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Remote development (M21, ADR 0050): a remote window — this window connected to <c>codalus-server</c> on an SSH
/// machine or a WSL distribution — opens a folder or solution there. The build and language hosts, terminals and the
/// debugger run on the server; the editor keeps its buffers here and reads and writes files through it. The status
/// bar shows the connection and its round trip; the Ports window the forwarded ports.
/// </summary>
public sealed partial class ShellHost
{
    public const string RemoteStatusItem = "codalus.remote";
    public const string AutoForwardPortsSetting = "remote.autoForwardPorts";

    /// <summary>Simulated round trip for budgets and tests (milliseconds), applied to a remote window's connection.</summary>
    public const string RemoteLatencyVariable = "CODALUS_REMOTE_LATENCY_MS";

    /// <summary>The terminal profile of a remote window: the user's login shell on the remote machine.</summary>
    public static TerminalProfile RemoteShellProfile => new("remote", Localizer.Get("msg.remote.remoteShell", "Remote shell"), "$remote-login-shell", [], "remote");

    private IReadOnlyList<TerminalProfile>? _localProfiles;

    /// <summary>The session of a remote window, or null for a local one.</summary>
    public RemoteSession? Remote { get; private set; }

    public RemotePortsViewModel PortsWindow { get; private set; } = null!;

    /// <summary>Opens a URL of a forwarded port (tests replace it).</summary>
    public Action<Uri> RemoteBrowser { get; set; } = ShellIntegration.OpenUrl;

    /// <summary>Starts another <c>codalus</c> for a remote window (tests replace it): its arguments.</summary>
    public Action<IReadOnlyList<string>> StartWindow { get; set; } = arguments =>
    {
        if (Environment.ProcessPath is { } self)
        {
            var start = new ProcessStartInfo(self) { UseShellExecute = false };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            Process.Start(start)?.Dispose();
        }
    };

    private OutputChannel RemoteLog => Workbench.Output.GetOrCreate("codalus.remote", "Remote");

    private void InitializeRemote() => PortsWindow = new RemotePortsViewModel(this);

    /// <summary>Whether <paramref name="path"/> is a remote window's file (served by its server).</summary>
    public bool IsRemotePath(string path) => Remote is not null && FileSystems.IsRemote(path);

    /// <summary>A path for messages: a remote file's path on its machine, with the machine.</summary>
    public string RemoteDisplay(string path) =>
        Remote is { } remote && remote.Map.Covers(path) ? $"{remote.Map.ToRemote(path)} ({remote.Display})" : path;

    // ------------------------------------------------------------------ connecting

    /// <summary>The hosts a remote window copies to the server: the build, C# and markup hosts this shell runs.</summary>
    internal static IReadOnlyList<BundlePart> RemoteHostParts()
    {
        var parts = new List<BundlePart>();
        void Add(string name, string? hostPath)
        {
            if (hostPath is not null && Path.GetDirectoryName(Path.GetFullPath(hostPath)) is { } folder && Directory.Exists(folder))
            {
                parts.Add(new BundlePart(name, folder));
            }
        }

        static string? PathOf(ProcessLaunchInfo? launch) =>
            launch is null ? null : launch.FileName == "dotnet" && launch.Arguments.Count > 0 ? launch.Arguments[0] : launch.FileName;

        Add("buildhost", BuildHostLocator.Resolve());
        Add("lshost", PathOf(HostLaunchInfo.Resolve()));
        Add("markuphost", PathOf(MarkupHostLaunch.Resolve()));
        return parts;
    }

    /// <summary>
    /// The options a remote window connects with: the hosts to carry over (and the plugin host with the plugins that
    /// run on the workspace's machine, ADR 0057), a simulated latency if one is set.
    /// </summary>
    public RemoteSessionOptions DefaultRemoteOptions(RemoteTargetSpec spec) =>
        new(spec, ShellInfo.Version, Paths.Cache) { Hosts = [.. RemoteHostParts(), .. WorkspacePluginParts()], Latency = SimulatedLatency(), Downloads = Downloads };

    /// <summary>The plugin host and each <c>runsOn: workspace</c> plugin's folder, for the server bundle.</summary>
    internal IReadOnlyList<BundlePart> WorkspacePluginParts()
    {
        var plugins = Plugins.Plugins.Where(p => p.RunsOnWorkspace && p.IsUsable && !p.IsDeclarative && Directory.Exists(p.InstallPath)).ToList();
        if (plugins.Count == 0 || PluginHostLocator.Resolve() is not { } host)
        {
            return [];
        }

        var hostPath = host.FileName == "dotnet" && host.Arguments.Count > 0 ? host.Arguments[0] : host.FileName;
        return [new BundlePart("pluginhost", Path.GetDirectoryName(Path.GetFullPath(hostPath))!), .. plugins.Select(p => new BundlePart("plugins/" + p.Id, p.InstallPath))];
    }

    private static TimeSpan? SimulatedLatency() =>
        int.TryParse(Environment.GetEnvironmentVariable(RemoteLatencyVariable), NumberStyles.None, CultureInfo.InvariantCulture, out var ms) && ms > 0
            ? TimeSpan.FromMilliseconds(ms)
            : null;

    /// <summary>
    /// Makes this window a remote window: connects to <paramref name="spec"/> (installing or updating the server there),
    /// moves the hosts, terminals and file system to it, and opens <paramref name="remotePath"/> (a folder, solution,
    /// project or file there) when given. False when it couldn't connect (it said why).
    /// </summary>
    public async Task<bool> ConnectRemoteAsync(RemoteTargetSpec spec, string? remotePath, RemoteSessionOptions? options = null)
    {
        if (Remote is not null)
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.remote.thisWindowIsAlreadyConnectedTo", "This window is already connected to {0}. Open Remote opens another window.", Remote.Display));
            return false;
        }

        options ??= DefaultRemoteOptions(spec);
        Workbench.StatusBar.Set(new StatusBarItem(RemoteStatusItem, $"$(sync) {spec.Display}…", StatusBarAlignment.Left, 100, ContributionSource.Shell.Id) { Tooltip = Localizer.Get("msg.remote.statusConnecting", "Connecting…") });
        var progress = new Progress<string>(line =>
        {
            RemoteLog.AppendLine(line);
            StatusBar.ShowMessage(line);
        });
        RemoteSession session;
        try
        {
            session = await Task.Run(() => RemoteSession.ConnectAsync(options, remotePath, progress, CancellationToken.None)).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException or System.ComponentModel.Win32Exception or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException or UnauthorizedAccessException)
        {
            RemoteLog.AppendLine($"[error] {spec.Display}: {ex}");
            StatusBar.ClearMessage();
            Workbench.StatusBar.Remove(RemoteStatusItem);
            if (ex is HostRuntimeMissingException missing && ReportHostRuntimeMissing(missing))
            {
                return false; // the local server's .NET runtime isn't installed: the runtime's notification offers it
            }

            Workbench.Notifications.Error(Localizer.Format("msg.remote.couldntConnectTo", "Couldn't connect to {0}: {1}", spec.Display, ex.Message));
            return false;
        }

        StatusBar.ClearMessage();
        Remote = session;
        Solutions.Placement = session.Place;
        await Plugins.SetWorkspacePlacementAsync(new WorkspacePlacement(session.Place, session.ToBundlePath)).ConfigureAwait(true);
        await Languages.ReplaceHostsAsync(session.Place).ConfigureAwait(true); // a local C# host from before stops: its files are this machine's
        _localProfiles ??= Terminals.Profiles;
        Terminals.Profiles = [RemoteShellProfile];
        Terminals.PtyFactory = info => session.StartTerminal(info, loginShell: info.FileName == RemoteShellProfile.Executable);
        session.Connection.Log += (_, line) => RemoteLog.AppendLine(line);
        session.Disconnected += (_, error) => Ui.Post(() => OnRemoteDisconnected(session, error));
        session.Connection.Reconnecting += (_, error) => Ui.Post(() =>
        {
            RemoteLog.AppendLine($"The connection to {session.Display} dropped{(error is null ? string.Empty : " (" + error.Message + ")")}; reconnecting…");
            UpdateRemoteStatus();
        });
        session.Connection.Reconnected += (_, down) => Ui.Post(() =>
        {
            RemoteLog.AppendLine($"Reconnected to {session.Display} after {down.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s; nothing was lost.");
            UpdateRemoteStatus();
        });
        session.LatencyChanged += (_, _) => Ui.Post(UpdateRemoteStatus);
        session.Ports.AutoForward = Workbench.Settings.GetBoolean(AutoForwardPortsSetting, true);
        session.Ports.Changed += (_, _) => Ui.Post(PortsWindow.Refresh);
        session.Ports.AutoForwarded += (_, port) => Ui.Post(() => OnPortAutoForwarded(port));
        Workbench.Context.Set("remoteConnected", true);
        UpdateRemoteStatus();
        PortsWindow.Refresh();
        var server = session.Connection.Server;
        RemoteLog.AppendLine($"Connected to {session.Display}: codalus-server {server.ServerVersion} on {server.Os} {server.Architecture} as {server.User}; .NET {server.DotnetVersion ?? "not installed"}{(server.Dotnet is { } d ? " (" + d + ")" : string.Empty)}.");
        if (server.Dotnet is null)
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.remote.netIsntInstalledOnProjectsWont", ".NET isn't installed on {0}: projects won't load or build there. Files and the terminal work.", session.Display));
        }
        else if (session.HostsMissing)
        {
            Workbench.Notifications.Warning(Localizer.Format("msg.remote.hostsNotDownloaded", "The hosts for other platforms aren't downloaded, so projects won't load or build on {0}. Files and the terminal work. Tools → Components downloads or imports them; then open the remote window again.", session.Display));
        }

        if (remotePath is not null)
        {
            await OpenRemoteAsync(session.Map.ToLocal(remotePath)).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>
    /// Opens a remote path (in this machine's form): a folder's solution (<c>.slnx</c>, then <c>.sln</c>, then a single
    /// project) or the folder itself, a solution or project, or a file in the editor.
    /// </summary>
    public async Task OpenRemoteAsync(string path)
    {
        if (Remote is not { } remote)
        {
            return;
        }

        FileEntryInfo stat;
        try
        {
            stat = await remote.FileSystem.StatAsync(path, CancellationToken.None).ConfigureAwait(true);
        }
        catch (IOException ex)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.remote.couldntOpen", "Couldn't open {0}: {1}", RemoteDisplay(path), ex.Message));
            return;
        }

        if (!stat.Exists)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.remote.doesntExist", "'{0}' doesn't exist.", RemoteDisplay(path)));
            return;
        }

        remote.MountWorkspace(stat.IsDirectory ? path : Path.GetDirectoryName(path)!);
        if (stat.IsDirectory)
        {
            var entries = await remote.FileSystem.ReadDirectoryAsync(path, CancellationToken.None).ConfigureAwait(true);
            foreach (var pattern in s_openPatterns)
            {
                var extension = pattern[1..];
                var matches = entries.Where(e => !e.IsDirectory && e.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).ToList();
                if (matches.Count == 1 || (matches.Count > 1 && extension is ".slnx" or ".sln"))
                {
                    await OpenSolutionAsync(Path.Combine(path, matches.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).First().Name)).ConfigureAwait(true);
                    return;
                }
            }

            await OpenFolderWorkspaceAsync(path).ConfigureAwait(true);
            return;
        }

        if (s_openPatterns.Any(p => path.EndsWith(p[1..], StringComparison.OrdinalIgnoreCase)))
        {
            await OpenSolutionAsync(path).ConfigureAwait(true);
            return;
        }

        await OpenFileAsync(path).ConfigureAwait(true);
    }

    private void OnRemoteWorkspaceOpened(string path)
    {
        RemoteLog.AppendLine($"Opened {RemoteDisplay(path)}.");
        UpdateRemoteStatus();
    }

    private void UpdateRemoteStatus()
    {
        if (Remote is not { } remote)
        {
            Workbench.StatusBar.Remove(RemoteStatusItem);
            return;
        }

        var connected = remote.Connection.IsConnected;
        if (connected && !remote.Connection.IsLinked)
        {
            Workbench.StatusBar.Set(new StatusBarItem(RemoteStatusItem, Localizer.Format("msg.remote.statusReconnecting", "$(sync) {0}: reconnecting…", remote.Display), StatusBarAlignment.Left, 100, ContributionSource.Shell.Id)
            {
                Tooltip = Localizer.Format("msg.remote.statusReconnectingTooltip", "The connection to {0} dropped. Reconnecting; the server keeps running, and nothing is lost meanwhile.", remote.Display),
                Command = "remote.menu",
                AccessibleName = Localizer.Format("msg.remote.statusReconnectingAccessibleName", "Reconnecting to {0}", remote.Display),
            });
            return;
        }

        var latency = remote.Latency is { } rtt ? " · " + Math.Max(1, (int)Math.Round(rtt.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture) + " ms" : string.Empty;
        Workbench.StatusBar.Set(new StatusBarItem(RemoteStatusItem, connected ? $"$(link) {remote.Display}{latency}" : Localizer.Format("msg.remote.statusDisconnected", "$(warning) {0}: disconnected", remote.Display), StatusBarAlignment.Left, 100, ContributionSource.Shell.Id)
        {
            Tooltip = connected
                ? Localizer.Format("msg.remote.statusConnectedTooltip", "Remote window on {0} (codalus-server {1}); round trip{2}. Click for remote actions.", remote.Display, remote.Connection.Server.ServerVersion, latency)
                : Localizer.Format("msg.remote.statusDisconnectedTooltip", "The connection to {0} was lost.", remote.Display),
            Command = "remote.menu",
            AccessibleName = connected ? Localizer.Format("msg.remote.statusConnectedAccessibleName", "Connected to {0}", remote.Display) : Localizer.Format("msg.remote.statusDisconnectedAccessibleName", "Disconnected from {0}", remote.Display),
        });
    }

    private void OnRemoteDisconnected(RemoteSession session, Exception? error)
    {
        if (!ReferenceEquals(Remote, session))
        {
            return;
        }

        RemoteLog.AppendLine($"[error] The connection to {session.Display} ended{(error is null ? "." : ": " + error.Message)}");
        UpdateRemoteStatus();
        Workbench.Notifications.Error(Localizer.Format("msg.remote.theConnectionToWasLostUnsaved", "The connection to {0} was lost. Unsaved changes are kept in the editor; reconnect by opening the remote window again.", session.Display));
    }

    private void OnPortAutoForwarded(ForwardedPort port)
    {
        RemoteLog.AppendLine($"Port {port.RemotePort.ToString(CultureInfo.InvariantCulture)} on {Remote?.Display} is forwarded to {port.LocalAddress}.");
        _ = OfferBrowserAsync(port);
    }

    private async Task OfferBrowserAsync(ForwardedPort port)
    {
        var openInBrowser = Localizer.Get("msg.remote.openInBrowser", "Open in Browser");
        var showPorts = Localizer.Get("msg.remote.showPorts", "Show Ports");
        var message = port.ProcessName is { } name
            ? Localizer.Format("msg.remote.portOfProcessOnIsForwardedTo", "Port {0} ({1}) on {2} is forwarded to {3}.", port.RemotePort.ToString(CultureInfo.InvariantCulture), name, Remote?.Display, port.LocalAddress)
            : Localizer.Format("msg.remote.portOnIsForwardedTo", "Port {0} on {1} is forwarded to {2}.", port.RemotePort.ToString(CultureInfo.InvariantCulture), Remote?.Display, port.LocalAddress);
        var choice = await Workbench.Notifications.Info(message, openInBrowser, showPorts).Result.ConfigureAwait(true);
        if (choice == openInBrowser)
        {
            RemoteBrowser(new Uri("http://" + port.LocalAddress + "/"));
        }
        else if (choice == showPorts)
        {
            ShowPorts();
        }
    }

    /// <summary>Closes the connection: the solution closes, the hosts stop, and the window is local again.</summary>
    public async Task DisconnectRemoteAsync()
    {
        if (Remote is not { } remote)
        {
            return;
        }

        if (Solutions.IsOpen && !await CloseSolutionAsync().ConfigureAwait(true))
        {
            return; // the save-changes dialog was cancelled: the connection stays
        }

        foreach (var terminal in Terminals.Sessions)
        {
            Terminals.Close(terminal);
        }

        Remote = null;
        Solutions.Placement = null;
        await Plugins.SetWorkspacePlacementAsync(null).ConfigureAwait(true);
        await Languages.ReplaceHostsAsync(null).ConfigureAwait(true);
        Terminals.PtyFactory = null;
        Terminals.Profiles = _localProfiles ?? Terminals.Profiles;
        Workbench.Context.Set("remoteConnected", false);
        await remote.DisposeAsync().ConfigureAwait(true);
        UpdateRemoteStatus();
        PortsWindow.Refresh();
        RemoteLog.AppendLine($"Disconnected from {remote.Display}.");
    }

    // ------------------------------------------------------------------ commands

    /// <summary>
    /// Open Remote: picks SSH or a WSL distribution and the remote folder, then opens a remote window on it (another
    /// window; this one when it has nothing open). <paramref name="argument"/> may be a target (<c>ssh:host</c>,
    /// <c>wsl:Ubuntu</c>).
    /// </summary>
    public async Task OpenRemoteWindowAsync(string? argument = null)
    {
        var spec = RemoteTargetSpec.Parse(argument, containerTool: ContainerEngine.Tool);
        if (spec is null)
        {
            List<QuickPickItem> items = [new("SSH…") { Tag = "ssh", Detail = Localizer.Get("msg.remote.sshDetail", "A Linux or macOS machine, through your ssh: its config, keys and agent") }];
            if (OperatingSystem.IsWindows())
            {
                foreach (var distribution in await RemoteTargets.WslDistributionsAsync(CancellationToken.None).ConfigureAwait(true))
                {
                    items.Add(new QuickPickItem("WSL: " + distribution) { Tag = "wsl:" + distribution, Detail = Localizer.Get("msg.remote.wslDetail", "A distribution of the Windows Subsystem for Linux") });
                }
            }

            // Running containers (M21b), through the engine of the settings; none listed when there's no engine.
            try
            {
                using var listing = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                foreach (var container in (await ContainerEngine.ContainersAsync(listing.Token).ConfigureAwait(true)).Where(c => c.IsRunning))
                {
                    items.Add(new QuickPickItem(Localizer.Format("msg.remote.containerItem", "Container: {0}", container.Name)) { Tag = "container:" + container.Name, Detail = container.Image });
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException or IOException)
            {
                Workbench.Log.AppendLine($"[remote] No containers listed: {ex.Message}");
            }

            if (await Palette.ShowAsync(items, Localizer.Get("msg.remote.openARemoteWindowOn", "Open a remote window on…")).ConfigureAwait(true) is not { Tag: string picked })
            {
                return;
            }

            if (picked == "ssh")
            {
                var host = await Dialogs.InputAsync(Localizer.Get("msg.remote.openRemoteOverSsh", "Open Remote over SSH"), Localizer.Get("msg.remote.theHostAsForSshUser", "The host, as for ssh: user@host, user@host:port, or a Host of ~/.ssh/config. Keys and agents only; a password prompt can't appear."), string.Empty,
                    text => RemoteTargetSpec.Parse("ssh:" + text) is null ? Localizer.Get("msg.remote.notAnSshHost", "That isn't a host ssh takes.") : null).ConfigureAwait(true);
                if (host is null)
                {
                    return;
                }

                picked = "ssh:" + host;
            }

            spec = RemoteTargetSpec.Parse(picked, containerTool: ContainerEngine.Tool);
            if (spec is null)
            {
                return;
            }
        }

        var path = await Dialogs.InputAsync(Localizer.Get("msg.remote.openRemote", "Open Remote"), Localizer.Format("msg.remote.theFolderSolutionOrProjectTo", "The folder, solution or project to open on {0} (an absolute path there; ~ is the home folder).", spec.Display), "~",
            text => text.Trim().Length > 0 && (text.Trim().StartsWith('/') || text.Trim().StartsWith('~')) ? null : Localizer.Get("msg.remote.anAbsolutePathOrOneInHome", "An absolute path, or one in ~.")).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        path = path.Trim();
        if (Remote is null && !Solutions.IsOpen && !Editors.Any())
        {
            if (await ConnectRemoteAsync(spec, path.StartsWith('~') ? null : path).ConfigureAwait(true) && path.StartsWith('~') && Remote is { } remote)
            {
                await OpenRemoteAsync(remote.Map.ToLocal(remote.Connection.Server.Home.TrimEnd('/') + path[1..])).ConfigureAwait(true);
            }

            return;
        }

        List<string> arguments = ["--remote", spec.ToString(), path];
        if (Options.UserDataDir is { } userData)
        {
            arguments.AddRange(["--user-data-dir", userData]);
        }

        StartWindow(arguments);
        StatusBar.ShowMessage(Localizer.Format("msg.remote.openingARemoteWindowOn", "Opening a remote window on {0}…", spec.Display), TimeSpan.FromSeconds(5));
    }

    /// <summary>The remote actions (the status bar item's menu).</summary>
    public async Task ShowRemoteMenuAsync()
    {
        List<QuickPickItem> items = [new(Localizer.Get("msg.remote.openRemoteWindow", "Open Remote Window…")) { Tag = "remote.open" }];
        if (Remote is { } remote)
        {
            items.Insert(0, new QuickPickItem(Localizer.Get("msg.remote.showForwardedPorts", "Show Forwarded Ports")) { Tag = "remote.ports", Detail = Localizer.Format("msg.remote.forwardedCount", "{0} forwarded", remote.Ports.Forwarded.Count.ToString(CultureInfo.InvariantCulture)) });
            items.Insert(1, new QuickPickItem(Localizer.Get("msg.remote.forwardAPortEllipsis", "Forward a Port…")) { Tag = "remote.forwardPort" });
            items.Add(new QuickPickItem(Localizer.Get("msg.remote.showTheRemoteLog", "Show the Remote Log")) { Tag = "remote.showLog" });
            items.Add(new QuickPickItem(Localizer.Get("msg.remote.closeRemoteConnection", "Close Remote Connection")) { Tag = "remote.close", Detail = remote.Display });
        }

        if (await Palette.ShowAsync(items, Remote?.Display ?? Localizer.Get("msg.remote.remote", "Remote")).ConfigureAwait(true) is { Tag: string command })
        {
            await Workbench.Commands.ExecuteAsync(command, [], CancellationToken.None).ConfigureAwait(true);
        }
    }

    public void ShowPorts()
    {
        PortsWindow.Refresh();
        Layout.ShowToolWindow(RemotePortsViewModel.ToolWindowId, focus: true);
    }

    public void ShowRemoteLog() => Workbench.Output.Show(RemoteLog);

    /// <summary>Forwards a port of the remote machine (asks for it when <paramref name="argument"/> is null).</summary>
    public async Task ForwardPortAsync(string? argument = null)
    {
        if (Remote is not { } remote)
        {
            Workbench.Notifications.Info(Localizer.Get("msg.remote.portsAreForwardedInARemote", "Ports are forwarded in a remote window."));
            return;
        }

        argument ??= await Dialogs.InputAsync(Localizer.Get("msg.remote.forwardAPort", "Forward a Port"), Localizer.Format("msg.remote.thePortOnToReachFrom", "The port on {0} to reach from this machine.", remote.Display), string.Empty,
            text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536 ? null : Localizer.Get("msg.remote.aPortNumber", "A port number, 1 to 65535.")).ConfigureAwait(true);
        if (argument is null || !int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var port))
        {
            return;
        }

        try
        {
            var forwarded = remote.Ports.Forward(port);
            StatusBar.ShowMessage(Localizer.Format("msg.remote.portOnIsForwardedTo", "Port {0} on {1} is forwarded to {2}.", port.ToString(CultureInfo.InvariantCulture), remote.Display, forwarded.LocalAddress), TimeSpan.FromSeconds(5));
            PortsWindow.Refresh();
        }
        catch (System.Net.Sockets.SocketException ex)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.remote.couldntForwardPort", "Couldn't forward port {0}: {1}", port.ToString(CultureInfo.InvariantCulture), ex.Message));
        }
    }

    // ------------------------------------------------------------------ run and debug on the remote machine

    /// <summary>
    /// Run (in a terminal there) or debug (netcoredbg there, through the server) a project of a remote window: its
    /// launch profile's arguments, folder and variables, in the remote machine's terms. A web app's URL opens once its
    /// port is forwarded.
    /// </summary>
    private async Task StartRemoteAsync(RemoteSession remote, string project, Projects.Protocol.RunInfo info, LaunchProfile? profile, bool debug)
    {
        var plan = Runs.Adjust(LaunchPlanner.Plan(info, profile));
        if (remote.Dotnet is { } dotnet && !string.Equals(Path.GetFileNameWithoutExtension(plan.FileName), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            // An apphost finds its runtime through DOTNET_ROOT when .NET isn't in a default place (~/.dotnet).
            plan = plan with { Environment = new Dictionary<string, string>(plan.Environment, StringComparer.Ordinal) { ["DOTNET_ROOT"] = Path.GetDirectoryName(dotnet)! } };
        }

        var name = Path.GetFileNameWithoutExtension(project);
        if (!debug)
        {
            var terminal = Terminals.Run(name + " (" + remote.Display + ")", plan.FileName, plan.SplitArguments(), plan.WorkingDirectory, plan.Environment);
            Layout.ShowToolWindow(TerminalViewModel.ToolWindowId);
            TerminalWindow.Show(terminal);
        }
        else
        {
            var start = await RemoteDebuggerAsync(remote).ConfigureAwait(true);
            if (start is null)
            {
                return;
            }

            DebugLog.AppendLine($"> {plan.FileName} {plan.Arguments}   (on {remote.Display})".TrimEnd());
            var arguments = new LaunchArguments(plan.FileName, [.. plan.SplitArguments()], plan.WorkingDirectory, new Dictionary<string, string>(plan.Environment));
            Debugger.JustMyCode = Workbench.Settings.GetBoolean(JustMyCodeSetting, true);
            Debugger.StepFiltering = Workbench.Settings.GetBoolean(StepFilteringSetting, true);
            Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId, focus: false);
            if (!Debugger.IsActive)
            {
                UseRemoteCompanion(start.Value.Companion); // the session's: a program that joins it (#547) is on the same machine
            }

            await Debugger.LaunchOrJoinAsync(new DebugLaunch(name, plan) { Remote = new RemoteLaunch(start.Value.Adapter, arguments, new SourceMap(), remote.Display) }, CancellationToken.None).ConfigureAwait(true);
        }

        if (plan.BrowserUrl is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback)
        {
            _ = BrowseWhenForwardedAsync(remote, uri);
        }
    }

    /// <summary>
    /// The debugger of a remote window, started through its server, and its companion there. On the machine it is what
    /// a session on a remote target gets (<see cref="EnsureRemoteDebuggerAsync"/>): the Codalus debugger's bundle for
    /// the machine's platform, copied on first use (M58b, ADR 0094), or netcoredbg when <c>debug.adapter</c> chooses it
    /// or no bundle is shipped for the platform. The hosts a remote window carries can't be the debugger: the debug
    /// host has a native library (dbgshim) of this machine's platform only, and the other machine is often another.
    /// The local stand-in runs this machine's debugger.
    /// </summary>
    private async Task<(DebugAdapterStartInfo Adapter, ProcessLaunchInfo? Companion)?> RemoteDebuggerAsync(RemoteSession remote)
    {
        (DebugAdapterStartInfo, ProcessLaunchInfo?) Codalus(string program, IReadOnlyList<string> arguments) =>
            (new DebugAdapterStartInfo(program, [.. arguments, CoreClrAdapter.AdapterArgument], null, null, remote.Display) { Launcher = remote.DebugLauncher, IsCodalus = true },
             new ProcessLaunchInfo(program, arguments) { Launcher = remote.Launcher, ToolTelemetryOptOut = true }); // the companion host (M59)
        (DebugAdapterStartInfo, ProcessLaunchInfo?) Netcoredbg(string path) =>
            (new DebugAdapterStartInfo(path, ["--interpreter=vscode"], null, null, remote.Display) { Launcher = remote.DebugLauncher }, null);

        if (remote.Spec.Target is { } target)
        {
            return await EnsureRemoteDebuggerAsync(target).ConfigureAwait(true) is { } debugger
                ? debugger.IsCodalus ? Codalus(debugger.Path, []) : Netcoredbg(debugger.Path)
                : null;
        }

        if (Debugger.UsesCodalusAdapter && DebugCompanion.Resolve() is { } host)
        {
            return Codalus(host.FileName, host.Arguments);
        }

        if (DebugAdapterLocator.Resolve() is { } local)
        {
            return Netcoredbg(local);
        }

        Workbench.Notifications.Error(Debugger.UsesCodalusAdapter
            ? Localizer.Get("msg.remote.theDebuggerWasNotFound", "The debugger (codalus-debughost) was not found.")
            : Localizer.Get("msg.remote.theDebuggerNetcoredbgWasNotFound", "The debugger (netcoredbg) was not found."));
        return null;
    }

    /// <summary>Opens a web app's URL once its port is forwarded (on the local port it got), for up to a minute.</summary>
    private async Task BrowseWhenForwardedAsync(RemoteSession remote, Uri url)
    {
        var started = Stopwatch.StartNew();
        while (started.Elapsed < TimeSpan.FromMinutes(1) && ReferenceEquals(Remote, remote))
        {
            if (remote.Ports.Forwarded.FirstOrDefault(p => p.RemotePort == url.Port) is { } port)
            {
                RemoteBrowser(new UriBuilder(url) { Host = "localhost", Port = port.LocalPort }.Uri);
                return;
            }

            await Task.Delay(500).ConfigureAwait(true);
        }
    }
}
