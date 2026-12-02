using System.Runtime.InteropServices;
using Avalonia;
using Codalus.Diagnostics.BenchEvents;

namespace Codalus.Shell;

internal static partial class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Started by git or ssh as askpass (ADR 0031): ask the shell that ran git, print the answer, exit.
        if (Codalus.Workbench.Git.AskpassClient.IsInvocation(args))
        {
            return Codalus.Workbench.Git.AskpassClient.Run(args[0], Console.Out, error: Console.Error);
        }

        BenchEvents.Emit(BenchEventNames.MainEntered);
        Infrastructure.Installation.Run();

        var options = ShellOptions.Parse(args);
        if (options.Remote is null && options.Path is { } path)
        {
            options = options with { Path = Path.GetFullPath(path) }; // `codalus .`, before the working folder moves
        }

        Infrastructure.Installation.LeaveAppFolder();
        if (options.ShowVersion || options.ShowHelp)
        {
            AttachToParentConsole();
            Console.Out.WriteLine(options.ShowVersion ? ShellInfo.VersionText : ShellOptions.HelpText);
            return 0;
        }

        if (options.UpdateNow)
        {
            AttachToParentConsole();
            return Infrastructure.Updates.UpdateNow(Console.Out);
        }

        // codalus --list-plugins and --install-plugin: the user plugins folder, without a window.
        if (options.ListPlugins || options.InstallPlugins.Count > 0)
        {
            AttachToParentConsole();
            var paths = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir);
            using var http = new HttpClient();
            var plugins = new Codalus.Workbench.Plugins.PluginCommandLine(paths.PluginsDirectory, Codalus.Platform.PlatformInfo.Current, new Codalus.Workbench.Plugins.PluginGallery(http))
            {
                SettingsFile = paths.SettingsFile,
            };
            var exitCode = 0;
            foreach (var plugin in options.InstallPlugins)
            {
                exitCode |= plugins.InstallAsync(plugin, Console.Out, CancellationToken.None).GetAwaiter().GetResult();
            }

            if (options.ListPlugins)
            {
                foreach (var line in plugins.List(options.ShowVersions))
                {
                    Console.Out.WriteLine(line);
                }
            }

            return exitCode;
        }

        // codalus mcp (M28c): an MCP server on stdio for an AI agent, relaying each call to the running IDE.
        if (options.Mcp)
        {
            AttachToParentConsole();

            // codalus mcp --folder (M60b): an IDE with no window on that folder, serving the same tools on stdio.
            if (options.Headless)
            {
                return Infrastructure.HeadlessIde.Run(options);
            }

            var paths = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir);
            var instance = Infrastructure.SingleInstance.PipeName(paths.State);

            // An external agent's session (M48): its own pipe, open only while that AI Chat session lives.
            var pipe = options.AgentSession is { Length: > 0 } session
                ? Codalus.Workbench.Ai.Mcp.McpBridge.SessionPipeName(instance, session)
                : Codalus.Workbench.Ai.Mcp.McpBridge.PipeName(instance);
            var notListening = options.AgentSession is { Length: > 0 } ? "The AI Chat session of Codalus IDE that started this agent has ended." : null;
            var input = new StreamReader(Console.OpenStandardInput(), new System.Text.UTF8Encoding(false));
            var output = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            // The tools are the running IDE's (its plugins' too, ADR 0092); the built-in list when it doesn't answer.
            var server = new Codalus.Workbench.Ai.Mcp.McpStdioServer(
                input,
                output,
                ct => Codalus.Workbench.Ai.Mcp.McpBridge.ListToolsAsync(pipe, notListening, ct),
                (tool, arguments, ct) => Codalus.Workbench.Ai.Mcp.McpBridge.CallToolAsync(pipe, tool, arguments, notListening, ct));
            server.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            return 0;
        }

        // codalus diff: hand it to the running shell of this user-data folder, if there is one.
        if (options.Diff is { } diff)
        {
            var paths = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir);
            if (Infrastructure.SingleInstance.TrySend(Infrastructure.SingleInstance.PipeName(paths.State), new Infrastructure.InstanceRequest("diff", [diff.Left, diff.Right])))
            {
                return 0;
            }
        }

        // codalus file[:line[:column]]: opens in the running window (unless --new-window), which comes to the front.
        if (options.OpenFile is { } open && !options.NewWindow && options.Bench is null && options.ExitOn is null && options.Remote is null && options.Path is null)
        {
            var paths = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir);
            string[] arguments = options.OpenAt is { } at
                ? [open, at.Line.ToString(System.Globalization.CultureInfo.InvariantCulture), at.Column.ToString(System.Globalization.CultureInfo.InvariantCulture)]
                : [open];
            if (Infrastructure.SingleInstance.TrySend(Infrastructure.SingleInstance.PipeName(paths.State), new Infrastructure.InstanceRequest("open", arguments)))
            {
                return 0;
            }
        }

        // codalus <folder or solution> (also Explorer's, the Finder's and the file managers' Open with…, M51): the running
        // window of this user-data folder takes it when it has nothing open; otherwise this process opens a new window.
        if (options.Path is { } openPath && options.Remote is null && !options.NewWindow && options.Bench is null && options.ExitOn is null
            && options.Screenshot is null && options.SmokeTest is null && options.Diff is null && options.Merge is null && options.WaitFile is null)
        {
            var paths = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir);
            if (Infrastructure.SingleInstance.Send(Infrastructure.SingleInstance.PipeName(paths.State), new Infrastructure.InstanceRequest("openPath", [openPath], Wait: true)) == true)
            {
                return 0;
            }
        }

        // codalus merge and --wait: the running shell does the work and answers when it's done (git waits for us).
        if (options.Merge is { } merge || options.WaitFile is not null)
        {
            var paths = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir);
            var request = options.Merge is { } m
                ? new Infrastructure.InstanceRequest("merge", [m.Local, m.Remote, m.Base, m.Merged], Wait: true)
                : new Infrastructure.InstanceRequest("wait", [options.WaitFile!], Wait: true);
            if (Infrastructure.SingleInstance.Send(Infrastructure.SingleInstance.PipeName(paths.State), request) is { } succeeded)
            {
                return succeeded ? 0 : 1;
            }
        }

        // Started from the Finder, macOS gives the app only the system's PATH: take the login shell's (dotnet, git…). An
        // interactive login shell can take a second (oh-my-zsh, nvm): it runs while the windowing system and the app's
        // resources load and the window shows; the startup's work and every process started meanwhile wait for it, not
        // the window (M56, ShellHost.EnvironmentReady).
        App.LoginShellImport = Codalus.Workbench.Setup.LoginShellPath.ShouldImport(Environment.GetEnvironmentVariable)
            ? Task.Run(Codalus.Workbench.Setup.LoginShellPath.Import)
            : Task.FromResult(false);
        App.Options = options;

        // workbench.uiScale and workbench.titleBar.merged (Linux): Avalonia's X11 backend reads its scale factor and
        // whether it draws the window's frame as it starts (UiScale, MergedTitleBar).
        var settingsFile = Codalus.Platform.AppPaths.Resolve(Codalus.Platform.PlatformInfo.Current, Environment.GetEnvironmentVariable, options.UserDataDir).SettingsFile;
        App.UiScaleApplied = Infrastructure.UiScale.Apply(settingsFile);
        App.MergedTitleBar = Infrastructure.MergedTitleBar.Applies(settingsFile, OperatingSystem.IsLinux());

        try
        {
            var code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return code != 0 ? code : ShellHost.ExitCode;
        }
        catch (InvalidOperationException ex) when (ex.StackTrace?.Contains("AppBuilder.Setup", StringComparison.Ordinal) == true)
        {
            // The windowing system couldn't start: no display (an SSH session, a Mac with its display asleep, Linux
            // without X or Wayland). Say so instead of crashing with a stack trace.
            AttachToParentConsole();
            Console.Error.WriteLine($"Codalus IDE needs a display and could not start its windowing system: {ex.Message}");
            Console.Error.WriteLine(OperatingSystem.IsLinux() ? "Set DISPLAY or WAYLAND_DISPLAY, or run it under xvfb-run." : "Run it in a desktop session with an active display.");
            return 3;
        }
    }

    // Also used by the Avalonia previewer and headless tests.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Without a GPU (a VM, a remote desktop, Xvfb; Mesa's llvmpipe is on GLX's blacklist) X11 draws into a software
            // framebuffer. Not retained, it is allocated for every frame, the whole window's size, and each one adds that
            // much memory pressure: scrolling the 100k-line file at 230 lines/s set off a full garbage collection every
            // 0.6 s, and every frame redrew the whole window since the last one's pixels were gone. Retained, the frame
            // keeps one buffer (the window's size, 8 MB at 1920x1080) and redraws only what changed.
            .With(Infrastructure.Rendering.X11(Environment.GetEnvironmentVariable(Infrastructure.Rendering.Variable), App.MergedTitleBar))
            // Without a GPU, Windows draws in software rather than through ANGLE on WARP, twice as fast (Rendering).
            .With(OperatingSystem.IsWindows()
                ? Infrastructure.Rendering.Windows(Environment.GetEnvironmentVariable(Infrastructure.Rendering.Variable), Infrastructure.Rendering.FirstAdapterIsSoftware)
                : new Win32PlatformOptions())
            .LogToTrace();

    /// <summary>A GUI-subsystem process on Windows has no console; borrow the parent's for <c>--version</c> and <c>--help</c>.</summary>
    private static void AttachToParentConsole()
    {
        if (OperatingSystem.IsWindows())
        {
            _ = AttachConsole(-1);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);
}
