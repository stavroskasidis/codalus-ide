using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Setup;

namespace Codalus.Shell.Tests;

/// <summary>Help → Check Environment and the install flow (M37), with a stand-in runner: nothing installs for real.</summary>
public sealed class EnvironmentShellTests
{
    private static readonly string[] s_installers = ["winget", "curl", "https://dotnet.microsoft.com/download"];

    /// <summary>The variables an install changes in this process (M49), restored after the test.</summary>
    private static readonly string[] s_dotnetVariables = ["DOTNET_ROOT", "PATH", "DOTNET_ROOT_X64", "DOTNET_ROOT_ARM64"];

    [AvaloniaFact]
    public async Task Check_environment_lists_the_tools_and_an_install_runs_only_after_consent()
    {
        await using var f = ShellFixture.Create();
        await f.RunAsync("help.checkEnvironment");
        await ShellFixture.PumpUntil(() => f.Shell.Layout.ActiveDocument is EnvironmentDocument);
        var page = ((EnvironmentDocument)f.Shell.Layout.ActiveDocument!).ViewModel;
        await ShellFixture.PumpUntil(() => page.Rows.Count > 0, seconds: 60);

        // This machine builds the repository: it has an SDK and git.
        Assert.Equal(ToolState.Found, page.Rows.Single(r => r.Tool.Id == "dotnet").Tool.State);
        Assert.Equal(ToolState.Found, page.Rows.Single(r => r.Tool.Id == "git").Tool.State);
        Assert.False(page.Rows.Single(r => r.Tool.Id == "dotnet").CanFix);

        // A missing SDK (stand-in), on a machine without dotnet in the terminal: the plan that fits is shown, and
        // declining runs nothing.
        var platform = f.Shell.Workbench.Platform;
        f.Shell.DescribeDotnetMachine = () => new DotnetInstallFacts(platform, platform == Codalus.Platform.PlatformKind.Windows ? @"C:\Users\u" : "/home/u") { HasWinget = true };
        var missing = new ToolStatus("dotnet", ".NET SDK", true, ToolState.Missing, "Opening .NET projects");
        var runs = new List<string>();
        Task<(int, string)> Runner(string program, IReadOnlyList<string> arguments, string? directory, CancellationToken token)
        {
            runs.Add(program + " " + string.Join(' ', arguments));
            return Task.FromResult((0, "installed\n"));
        }

        InstallPlan? shown = null;
        await Within(f, f.Shell.InstallToolAsync(missing, plan => { shown = plan; return Task.FromResult(false); }, Runner), 120, "the declined install");
        Assert.NotNull(shown);
        Assert.Contains(s_installers, i => shown!.Command.Contains(i, StringComparison.Ordinal)); // Microsoft's .pkg on macOS
        Assert.Empty(runs);

        // Agreed: a plan that runs here goes through the runner, then the check runs again. The "install" points this
        // process's DOTNET_ROOT and PATH at its folder (M37, M49): put back for the tests that run after this one.
        if (shown.Kind == InstallKind.Run)
        {
            var saved = s_dotnetVariables.ToDictionary(n => n, Environment.GetEnvironmentVariable);
            try
            {
                await Within(f, f.Shell.InstallToolAsync(missing, _ => Task.FromResult(true), Runner), 180, "the agreed install and the check after it");
                Assert.Single(runs);
                Assert.Contains("codalus.setup", f.Shell.Workbench.Output.Channels.Select(c => c.Id));
                await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(n => n.Message.Contains("is installed", StringComparison.Ordinal)));
            }
            finally
            {
                foreach (var (name, value) in saved)
                {
                    Environment.SetEnvironmentVariable(name, value);
                }
            }
        }
    }

    /// <summary>
    /// The setup's Tools step and Check Environment's Check Again read the user's environment again before they check: a
    /// .NET SDK or Node.js installed by hand while the IDE ran stayed "missing" until a restart (Linux).
    /// </summary>
    [AvaloniaFact]
    public async Task Check_again_reads_the_users_environment_again_before_it_checks()
    {
        await using var f = ShellFixture.Create();
        var before = f.EnvironmentRefreshes;
        var setup = new SetupViewModel(f.Shell, firstStart: false);
        await Within(f, setup.CheckToolsAsync(), 120, "the setup's check");
        Assert.Equal(before + 1, f.EnvironmentRefreshes);

        var window = new EnvironmentViewModel(f.Shell);
        await Within(f, window.CheckAsync(), 120, "Check Again");
        Assert.True(f.EnvironmentRefreshes >= before + 2);
    }

    /// <summary>
    /// The refresh itself (<see cref="ShellHost.RefreshEnvironmentAsync"/>), with a stand-in for the login shell: the new
    /// folders are logged and on this process's PATH, and the .NET root is chosen again. Calls at once share one read.
    /// </summary>
    [AvaloniaFact]
    public async Task Reading_the_environment_again_adds_what_was_installed_since_the_start()
    {
        await using var f = ShellFixture.Create();
        var saved = s_dotnetVariables.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        var folder = Path.Combine(f.UserData, "nvm-bin");
        var reads = 0;
        try
        {
            f.Shell.EnvironmentRefreshStandIn = null;
            f.Shell.ReadUserPath = () =>
            {
                Interlocked.Increment(ref reads);
                Thread.Sleep(200); // long enough for the second call to find this one running
                Environment.SetEnvironmentVariable("PATH", folder + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"));
                return [folder];
            };

            await Within(f, Task.WhenAll(f.Shell.RefreshEnvironmentAsync(), f.Shell.RefreshEnvironmentAsync()), 60, "the refresh");
            Assert.Equal(1, reads);
            Assert.Contains(folder, (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator));
            Assert.Contains($"[setup] The PATH has folders it didn't have when Codalus IDE started: {folder}.", f.Shell.Workbench.Log.GetText(), StringComparison.Ordinal);
        }
        finally
        {
            foreach (var (name, value) in saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    [AvaloniaFact]
    public async Task Install_dotnet_offers_each_way_with_the_one_that_fits_picked_and_runs_the_one_picked()
    {
        // The maintainer's Mac: the terminal's dotnet is Microsoft's .pkg's. Its .pkg fits; dotnet-install into ~/.dotnet
        // says the terminal won't see it.
        await using var f = ShellFixture.Create();
        f.Shell.DescribeDotnetMachine = () => new DotnetInstallFacts(Codalus.Platform.PlatformKind.MacOS, "/Users/u")
        {
            ShellDotnet = "/usr/local/bin/dotnet",
            ShellRoot = "/usr/local/share/dotnet",
            Arm64 = true,
        };
        var missing = new ToolStatus("dotnet", ".NET SDK", true, ToolState.Missing, "Opening .NET projects");
        Assert.Equal("pkg", f.Shell.PlanFor(missing)?.Option); // Check Environment's row: the one that fits
        var runs = new List<string>();
        Task<(int, string)> Runner(string program, IReadOnlyList<string> arguments, string? directory, CancellationToken token)
        {
            runs.Add(program + " " + string.Join(' ', arguments));
            return Task.FromResult((0, "installed\n"));
        }

        var saved = s_dotnetVariables.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        try
        {
            var dialog = f.Shell.Dialogs;
            var cancelled = f.Shell.InstallToolAsync(missing, run: Runner);
            await ShellFixture.PumpUntil(() => dialog.IsOpen);
            Assert.Equal(["pkg", "dotnet-install", "page"], dialog.Alternatives.Select(a => a.Id));
            Assert.Equal([true, false, false], dialog.Alternatives.Select(a => a.IsSelected));
            Assert.EndsWith("(recommended)", dialog.Alternatives[0].Label, StringComparison.Ordinal);
            Assert.Contains("sudo installer -pkg", dialog.Alternatives[0].Command, StringComparison.Ordinal);
            Assert.Null(dialog.Alternatives[0].Note);
            Assert.Contains("won't see this SDK", dialog.Alternatives[1].Note, StringComparison.Ordinal);
            dialog.Cancel();
            await Within(f, cancelled, 60, "the cancelled choice");
            Assert.Empty(runs);

            // Another way picked: one at a time, and that one runs.
            var picked = f.Shell.InstallToolAsync(missing, run: Runner);
            await ShellFixture.PumpUntil(() => dialog.IsOpen);
            dialog.Alternatives[1].IsSelected = true;
            Assert.Equal([false, true, false], dialog.Alternatives.Select(a => a.IsSelected));
            dialog.Accept();
            await Within(f, picked, 180, "the picked install and the check after it");
            Assert.Equal("bash -c curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel " + InstallPlans.HostChannel + " --install-dir \"/Users/u/.dotnet\"", Assert.Single(runs));
        }
        finally
        {
            foreach (var (name, value) in saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    [AvaloniaFact]
    public async Task The_ways_to_install_are_radio_buttons_with_their_commands_wrapped_in_the_dialog()
    {
        var sdk = new ToolStatus("dotnet", ".NET SDK", true, ToolState.Missing, "Opening .NET projects");
        var plans = InstallPlans.DotnetOptions(sdk, new DotnetInstallFacts(Codalus.Platform.PlatformKind.MacOS, "/Users/u") { ShellDotnet = "/usr/local/bin/dotnet", ShellRoot = "/usr/local/share/dotnet", Arm64 = true });
        var dialog = new DialogViewModel();
        var shown = dialog.ShowAsync(ShellHost.InstallChoice(sdk, plans));
        var view = new Codalus.Shell.Views.DialogView { DataContext = dialog, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var window = new Avalonia.Controls.Window { Width = 1280, Height = 800, Content = new Avalonia.Controls.Panel { Children = { view } } };
        window.Show();
        ShellFixture.Pump();
        ShellFixture.Pump();

        if (Environment.GetEnvironmentVariable("CODALUS_UI_SNAPSHOTS") is { Length: > 0 } snapshots)
        {
            Directory.CreateDirectory(snapshots);
            using var shot = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window);
            shot!.Save(Path.Combine(snapshots, "install-dotnet-choice.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }

        var radios = view.GetVisualDescendants().OfType<Avalonia.Controls.RadioButton>().ToList();
        Assert.Equal([true, false, false], radios.Select(r => r.IsChecked == true));
        var frame = view.GetVisualDescendants().OfType<Avalonia.Controls.Border>().First(b => b.Name == "Frame");
        var commands = view.GetVisualDescendants().OfType<Avalonia.Controls.SelectableTextBlock>().ToList();
        Assert.Equal(3, commands.Count);
        Assert.All(commands, c => Assert.True(c.Bounds.Width < frame.Bounds.Width, $"a command is {c.Bounds.Width} px wide in a {frame.Bounds.Width} px dialog"));
        Assert.True(frame.Bounds.Height < 800, $"the dialog is {frame.Bounds.Height} px high");

        // Another picked in the view: one at a time, and that one is the result.
        radios[1].IsChecked = true;
        ShellFixture.Pump();
        Assert.Equal([false, true, false], dialog.Alternatives.Select(a => a.IsSelected));
        dialog.Accept();
        await ShellFixture.PumpUntil(() => shown.IsCompleted); // its end resumes on the UI thread: not waited on there
        Assert.Equal(["dotnet-install"], (await shown).Checked);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_dotnet_install_in_the_terminal_is_awaited_and_its_exit_code_decides()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // cmd's pause hides the command's exit code: the check after it tells (and the .pkg is macOS')
        }

        await using var f = ShellFixture.Create();
        f.Shell.DescribeDotnetMachine = () => new DotnetInstallFacts(Codalus.Platform.PlatformKind.MacOS, "/Users/u") { ShellDotnet = "/usr/local/bin/dotnet", ShellRoot = "/usr/local/share/dotnet" };
        f.Shell.TerminalInstallStandIn = null; // the real terminal, with the harmless command below
        var missing = new ToolStatus("dotnet", ".NET SDK", true, ToolState.Missing, "Opening .NET projects");

        // The .pkg's way, with a command that fails at once in place of curl and sudo: the terminal ends, and its code is the install's.
        var failed = f.Shell.InstallToolAsync(missing, choose: plans => Task.FromResult<InstallPlan?>(plans.Single(p => p.Option == "pkg") with { Command = "exit 3" }));
        await Within(f, failed, 60, "the terminal's install");
        Assert.Contains(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains("failed (exit code 3)", StringComparison.Ordinal));
        Assert.Contains("exit code 3", f.Shell.Workbench.Output.Channels.Single(c => c.Id == "codalus.setup").GetText(), StringComparison.Ordinal);
    }

    /// <summary>
    /// No test installs for real, whatever its machine has: an install meant for the terminal (here Microsoft's
    /// <c>.pkg</c> under sudo, the one that fits a Mac whose <c>dotnet</c> is in <c>/usr/local/share/dotnet</c>) goes to
    /// <c>ShellFixture</c>'s stand-in, which starts no terminal and fails. A test once ran <c>curl</c> and
    /// <c>sudo installer</c> for real on such a Mac, sudo waiting for a password until the test's limit.
    /// </summary>
    [AvaloniaFact]
    public async Task A_test_never_starts_an_install_in_the_terminal()
    {
        await using var f = ShellFixture.Create();
        f.Shell.DescribeDotnetMachine = () => new DotnetInstallFacts(Codalus.Platform.PlatformKind.MacOS, "/Users/u") { ShellDotnet = "/usr/local/bin/dotnet", ShellRoot = "/usr/local/share/dotnet", Arm64 = true };
        var missing = new ToolStatus("dotnet", ".NET SDK", true, ToolState.Missing, "Opening .NET projects");
        var terminals = f.Shell.Terminals.Sessions.Count;

        await Within(f, f.Shell.InstallToolAsync(missing, _ => Task.FromResult(true)), 60, "the install");

        Assert.Equal("pkg", Assert.Single(f.TerminalInstalls).Option);
        Assert.Equal(terminals, f.Shell.Terminals.Sessions.Count);
        Assert.Contains(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains($"failed (exit code {ShellFixture.TerminalInstallExitCode})", StringComparison.Ordinal));
    }

    /// <summary>
    /// Awaits a shell operation for at most <paramref name="seconds"/>: one that waits on something that never comes (a
    /// trust dialog nobody answers, a host that never starts) fails the test, saying what, instead of hanging the run.
    /// </summary>
    private static async Task Within(ShellFixture f, Task operation, int seconds, string what)
    {
        var timeout = Task.Delay(TimeSpan.FromSeconds(seconds), TestContext.Current.CancellationToken);
        while (!operation.IsCompleted && !timeout.IsCompleted)
        {
            ShellFixture.Pump();
            await Task.WhenAny(operation, timeout, Task.Delay(15, TestContext.Current.CancellationToken));
        }

        if (!operation.IsCompleted)
        {
            Assert.Fail($"Timed out after {seconds} s: {what}." + (f.Shell.Dialogs.Request is { } dialog ? $" A dialog waits for an answer: \"{dialog.Title}\"." : string.Empty)
                + " Codalus IDE's log:\n" + f.Shell.Workbench.Log.GetText()[^Math.Min(3000, f.Shell.Workbench.Log.GetText().Length)..]);
        }

        await operation;
    }

    /// <summary>
    /// A temporary folder by its real path: OpenSolutionAsync resolves links (macOS's <c>/var</c> is
    /// <c>/private/var</c>), and the trust store compares spellings, so a folder trusted by its <c>/var</c> spelling
    /// isn't trusted for the solution, and the open waits on the trust dialog.
    /// </summary>
    private static string TempFolder(string prefix) => Codalus.Platform.RealPath.Resolve(Directory.CreateTempSubdirectory(prefix).FullName);

    /// <summary>
    /// M49: hosts that aren't started because the IDE's runtime is missing (the Mac's 0.4.0 nightly) make one actionable
    /// notification, however many there are, with M37's install; a program that isn't one of the IDE's hosts doesn't.
    /// Once that notification is answered or closed, a later failure (a solution opened afterwards) shows it again.
    /// </summary>
    [AvaloniaFact]
    public async Task A_missing_runtime_is_one_notification_at_a_time_that_offers_to_install_it()
    {
        await using var f = ShellFixture.Create();
        bool IsRuntimeNotification(Workbench.Notifications.Notification n) => n.Message.Contains("needs the .NET 99.0.0-rc.2.1 runtime", StringComparison.Ordinal);

        // A designer on the app's own runtime: its caller reports it, not this.
        Assert.False(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(Path.GetTempPath(), "app", "bin"), "codalus-winformsdesigner")));
        ShellFixture.Pump();
        Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, IsRuntimeNotification);

        // The plugin host, then the build host, then the language host (a development build's, outside the shell's
        // folder: the IDE's hosts by their names): one notification.
        foreach (var host in new[] { "pluginhost", "buildhost", "lshost" })
        {
            Assert.True(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(Path.GetTempPath(), "dev", host), "codalus-" + host)));
        }

        await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(IsRuntimeNotification));
        ShellFixture.Pump();
        var notification = Assert.Single(f.Shell.Workbench.Notifications.Items, IsRuntimeNotification);
        Assert.Equal("Codalus IDE needs the .NET 99.0.0-rc.2.1 runtime, which isn't installed (found: 10.0.9, 10.0.12 in /fake/dotnet). Without it, plugins, builds, language services and debugging can't start.", notification.Message);
        Assert.Equal(["Install .NET 99.0", "Check Environment"], notification.Actions);

        // Closed without installing: the next failure says it again, rather than nothing.
        f.Shell.Workbench.Notifications.Dismiss(notification);
        ShellFixture.Pump();
        Assert.True(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(Path.GetTempPath(), "dev", "buildhost"), "codalus-buildhost")));
        await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Count(IsRuntimeNotification) == 1);
        Assert.NotSame(notification, f.Shell.Workbench.Notifications.Items.Single(IsRuntimeNotification));
    }

    [AvaloniaFact]
    public async Task Without_any_sdk_the_runtime_failures_point_at_the_one_sdk_notification()
    {
        await using var f = ShellFixture.Create();
        f.Shell.UseEnvironmentCheck(new EnvironmentCheck(f.Shell.Workbench.Platform, _ => null, (_, _, _, _) => Task.FromResult((1, string.Empty)), _ => false)
        {
            SdkVersions = _ => [],
            InstalledFrameworks = (_, _) => [],
            DirectoryExists = _ => false,
        });
        foreach (var host in new[] { "pluginhost", "buildhost" })
        {
            Assert.True(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(AppContext.BaseDirectory, host), "codalus-" + host)));
        }

        await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(n => n.Message.StartsWith("The .NET SDK isn't installed", StringComparison.Ordinal)));
        ShellFixture.Pump();
        Assert.Single(f.Shell.Workbench.Notifications.Items, n => n.Message.StartsWith("The .NET SDK isn't installed", StringComparison.Ordinal));
        Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains("runtime, which isn't installed", StringComparison.Ordinal));
    }

    /// <summary>
    /// Issue #596: a build host the runtime refuses (<c>BadImageFormatException</c>, as a Windows install's ReadyToRun
    /// host did in a Linux dev container) fails the open, and the error's Show Logs opens the Build Host channel, which
    /// has the whole exception, not the shell log, which hasn't.
    /// </summary>
    [AvaloniaFact]
    public async Task Show_logs_on_a_failed_open_shows_the_build_hosts_channel_with_the_failure()
    {
        await using var f = ShellFixture.Create();
        var dir = TempFolder("codalus-596-");
        try
        {
            var folder = Path.Combine(dir, "App");
            Directory.CreateDirectory(folder);
            var solution = Path.Combine(folder, "App.slnx");
            File.WriteAllText(solution, "<Solution />\n");
            var host = Path.Combine(dir, "buildhost", "codalus-buildhost.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(host)!);
            File.WriteAllText(host, "not an assembly");
            File.WriteAllText(Path.ChangeExtension(host, ".runtimeconfig.json"), $$"""{ "runtimeOptions": { "rollForward": "Major", "framework": { "name": "Microsoft.NETCore.App", "version": "{{Environment.Version.Major}}.0.0" } } }""");
            f.Shell.BuildHostOverride = () => host;
            f.Shell.Trust.Trust(dir);
            bool IsError(Workbench.Notifications.Notification n) => n.Severity == Workbench.Notifications.NotificationSeverity.Error && n.Message.StartsWith("Could not open App.slnx", StringComparison.Ordinal);

            await Within(f, f.Shell.OpenSolutionAsync(solution), 60, "opening the solution whose build host isn't a program");
            await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(IsError), seconds: 60);
            var error = f.Shell.Workbench.Notifications.Items.First(IsError);
            Assert.Contains("BadImageFormatException", error.Message, StringComparison.Ordinal);
            Assert.Contains("Show Logs", error.Actions);

            f.Shell.Workbench.Notifications.Choose(error, "Show Logs");
            await ShellFixture.PumpUntil(() => f.Shell.Output.Selected?.Id == "codalus.buildhost");
            Assert.Contains("BadImageFormatException", f.Shell.Output.Selected!.GetText(), StringComparison.Ordinal);
            Assert.Contains($"[open] {solution}", f.Shell.Output.Selected.GetText(), StringComparison.Ordinal);
        }
        finally
        {
            f.Shell.BuildHostOverride = null;
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// A solution whose build host lacks its runtime opens once the runtime is installed: the one notification instead
    /// of an error, then RestartHostsAsync opens it again (here a stand-in build host, which then fails as a program,
    /// which shows the open was tried again). Hermetic: a fake .NET root (runtime 10.0.9, a <c>dotnet</c> that isn't a
    /// program) and a described machine, whatever .NET, <c>DOTNET_ROOT</c> or <c>CODALUS_SKIP_RUNTIME_CHECK</c> this one has.
    /// </summary>
    [AvaloniaFact]
    public async Task A_solution_waiting_for_the_runtime_opens_again_when_the_hosts_start_again()
    {
        await using var f = ShellFixture.Create();
        var dir = TempFolder("codalus-m49-solution-");
        try
        {
            var folder = Path.Combine(dir, "App");
            Directory.CreateDirectory(folder);
            var solution = Path.Combine(folder, "App.slnx");
            File.WriteAllText(solution, "<Solution />\n");
            var host = Path.Combine(dir, "buildhost", "codalus-buildhost.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(host)!);
            File.WriteAllText(host, "not an assembly");
            var config = Path.ChangeExtension(host, ".runtimeconfig.json");
            File.WriteAllText(config, """{ "runtimeOptions": { "rollForward": "Major", "framework": { "name": "Microsoft.NETCore.App", "version": "99.0.0" } } }""");

            // The fake root: dotnet (the muxer, not a program: starting it fails), host/fxr, and the 10.0.9 runtime.
            var root = Path.Combine(dir, "dotnet");
            var muxer = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            Directory.CreateDirectory(Path.Combine(root, "host", "fxr", "10.0.9"));
            var runtime = Path.Combine(root, "shared", Codalus.Rpc.FrameworkReference.NetCoreApp, "10.0.9");
            Directory.CreateDirectory(runtime);
            File.WriteAllText(Path.Combine(runtime, Codalus.Rpc.FrameworkReference.NetCoreApp + ".deps.json"), "{}");
            File.WriteAllText(muxer, "not a program");
            var launcher = new Codalus.Rpc.LocalProcessLauncher
            {
                Roots = new Codalus.Rpc.DotnetRootResolver { ProcessEnvironment = name => name is "DOTNET_ROOT" or "PATH" ? root : null },
            };
            f.Shell.Solutions.Placement = launch => launch with { FileName = muxer, Launcher = launcher };
            f.Shell.UseEnvironmentCheck(DescribedMachine(f, root));
            f.Shell.BuildHostOverride = () => host;
            f.Shell.Trust.Trust(dir);
            Assert.True(f.Shell.Trust.IsTrusted(Path.GetDirectoryName(Codalus.Platform.RealPath.Resolve(solution))!), "the solution's real folder is trusted: no trust dialog");
            bool IsError(Workbench.Notifications.Notification n) => n.Severity == Workbench.Notifications.NotificationSeverity.Error && n.Message.StartsWith("Could not open App.slnx", StringComparison.Ordinal);

            await Within(f, f.Shell.OpenSolutionAsync(solution), 60, "opening the solution whose build host lacks its runtime");
            await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(n => n.Message.Contains("needs the .NET 99.0.0 runtime", StringComparison.Ordinal)));
            Assert.Equal(solution, f.Shell.SolutionWaitingForRuntime);
            Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, IsError); // the one notification says it

            // "Installed": the build host's runtimeconfig now asks for what's there. The hosts start again.
            File.WriteAllText(config, """{ "runtimeOptions": { "rollForward": "Major", "framework": { "name": "Microsoft.NETCore.App", "version": "1.0.0" } } }""");
            await Within(f, f.Shell.RestartHostsAsync(), 120, "starting the hosts again and opening the waiting solution");
            await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(IsError), seconds: 60);
            Assert.Null(f.Shell.SolutionWaitingForRuntime);
            Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains("crashed repeatedly", StringComparison.Ordinal));
        }
        finally
        {
            f.Shell.BuildHostOverride = null;
            f.Shell.Solutions.Placement = null;
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// A build host that finds no SDK (exit code 3) on the solution's first open says why, with Check Environment: the
    /// first start's failure isn't swallowed as "the open reports it", and the open doesn't add "Could not open" too.
    /// </summary>
    [AvaloniaFact]
    public async Task No_sdk_on_the_first_open_is_the_check_environment_notification_once()
    {
        await using var f = ShellFixture.Create();
        var dir = TempFolder("codalus-m49-nosdk-");
        try
        {
            var solution = Path.Combine(dir, "App.slnx");
            File.WriteAllText(solution, "<Solution />\n");
            const string Why = "No .NET SDK was found. Install the .NET SDK to open solutions.";
            f.Shell.BuildHostOverride = () => Path.Combine(dir, "codalus-buildhost");
            f.Shell.Solutions.Placement = _ => OperatingSystem.IsWindows()
                ? new Codalus.Rpc.ProcessLaunchInfo("cmd.exe", ["/c", $"echo {Why} 1>&2 & exit /b 3"])
                : new Codalus.Rpc.ProcessLaunchInfo("/bin/sh", ["-c", $"echo '{Why}' >&2; exit 3"]);
            f.Shell.Trust.Trust(dir);
            Assert.True(f.Shell.Trust.IsTrusted(Path.GetDirectoryName(Codalus.Platform.RealPath.Resolve(solution))!), "the solution's real folder is trusted: no trust dialog");

            await Within(f, f.Shell.OpenSolutionAsync(solution), 60, "opening the solution whose build host finds no SDK");
            await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(n => n.Message.StartsWith("The solution can't be loaded", StringComparison.Ordinal)), seconds: 30);
            ShellFixture.Pump();
            var notification = Assert.Single(f.Shell.Workbench.Notifications.Items, n => n.Message.StartsWith("The solution can't be loaded", StringComparison.Ordinal));
            Assert.Equal("The solution can't be loaded: " + Why, notification.Message.TrimEnd());
            Assert.Equal(["Check Environment"], notification.Actions);
            Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, n => n.Message.StartsWith("Could not open", StringComparison.Ordinal));
        }
        finally
        {
            f.Shell.BuildHostOverride = null;
            f.Shell.Solutions.Placement = null;
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// The runtime notification hidden with Escape is in the center, unseen: the next failure shows it again (once),
    /// rather than counting it as showing.
    /// </summary>
    [AvaloniaFact]
    public async Task A_runtime_notification_hidden_with_escape_shows_again_on_the_next_failure()
    {
        await using var f = ShellFixture.Create();
        f.Shell.UseEnvironmentCheck(DescribedMachine(f, "/fake/root"));
        static bool IsRuntimeNotification(Workbench.Notifications.Notification n) => n.Message.Contains("runtime, which isn't installed", StringComparison.Ordinal);
        Assert.True(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(Path.GetTempPath(), "dev", "pluginhost"), "codalus-pluginhost")));
        await ShellFixture.PumpUntil(() => f.Shell.Notifications.Toasts.Any(t => IsRuntimeNotification(t.Model)));
        var first = Assert.Single(f.Shell.Workbench.Notifications.Items, IsRuntimeNotification);

        // While it's a toast, another failure adds nothing.
        Assert.True(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(Path.GetTempPath(), "dev", "lshost"), "codalus-lshost")));
        ShellFixture.Pump();
        Assert.Same(first, Assert.Single(f.Shell.Workbench.Notifications.Items, IsRuntimeNotification));

        // Escape: no toast, the notification still unanswered in the center. The next failure shows it again.
        f.Shell.Notifications.HideToasts();
        Assert.True(f.Shell.Notifications.HasLeftToasts(first));
        Assert.True(f.Shell.ReportHostRuntimeMissing(Missing(Path.Combine(Path.GetTempPath(), "dev", "buildhost"), "codalus-buildhost")));
        await ShellFixture.PumpUntil(() => f.Shell.Notifications.Toasts.Any(t => IsRuntimeNotification(t.Model)));
        ShellFixture.Pump();
        var again = Assert.Single(f.Shell.Workbench.Notifications.Items, IsRuntimeNotification);
        Assert.NotSame(first, again);
        Assert.True(first.Result.IsCompleted); // the hidden one was closed, not left behind
    }

    /// <summary>
    /// A machine whose .NET is at <paramref name="root"/>: an SDK, and the 10.0.9 runtime, but not the 99.0.0 one the
    /// IDE's hosts need.
    /// </summary>
    private static EnvironmentCheck DescribedMachine(ShellFixture f, string root)
    {
        static string N(string path) => path.Replace('\\', '/').TrimEnd('/');
        var variables = new Dictionary<string, string> { ["DOTNET_ROOT"] = root, ["PATH"] = root, ["HOME"] = "/fake/home" };
        return new EnvironmentCheck(f.Shell.Workbench.Platform, n => variables.GetValueOrDefault(n), (_, _, _, _) => Task.FromResult((1, string.Empty)),
            path => N(path) == N(root) + "/dotnet" || N(path) == N(root) + "/dotnet.exe")
        {
            HostFrameworks = [Codalus.Rpc.FrameworkReference.Create(Codalus.Rpc.FrameworkReference.NetCoreApp, Codalus.Rpc.FrameworkVersion.Parse("99.0.0"), Codalus.Rpc.RollForwardPolicy.Major)],
            SdkVersions = folder => N(folder) == N(root) ? ["10.0.100"] : [],
            InstalledFrameworks = (folder, _) => N(folder) == N(root) ? [Codalus.Rpc.FrameworkVersion.Parse("10.0.9")] : [],
            DirectoryExists = folder => N(folder) == N(root),
            RealPath = path => path,
        };
    }

    /// <summary>
    /// Install .NET from an update's warning also starts the IDE's own hosts again when its runtime is now there, and
    /// then checks the update again: both, not one or the other.
    /// </summary>
    [AvaloniaFact]
    public async Task Installing_the_runtime_from_an_update_starts_the_hosts_again_then_checks_the_update()
    {
        await using var f = ShellFixture.Create();
        var saved = s_dotnetVariables.ToDictionary(n => n, Environment.GetEnvironmentVariable);
        try
        {
            // A described machine whose hosts' root has the runtime once "installed".
            var variables = new Dictionary<string, string> { ["DOTNET_ROOT"] = "/fake/root", ["PATH"] = "/fake/bin", ["HOME"] = "/fake/home" };
            static string N(string path) => path.Replace('\\', '/');
            f.Shell.UseEnvironmentCheck(new EnvironmentCheck(f.Shell.Workbench.Platform, n => variables.GetValueOrDefault(n), (_, _, _, _) => Task.FromResult((1, string.Empty)),
                path => N(path) is "/fake/root/dotnet" or "/fake/root/dotnet.exe" or "/fake/bin/winget.exe")
            {
                HostFrameworks = [Codalus.Rpc.FrameworkReference.Create(Codalus.Rpc.FrameworkReference.NetCoreApp, Codalus.Rpc.FrameworkVersion.Parse("99.0.0"), Codalus.Rpc.RollForwardPolicy.Major)],
                SdkVersions = folder => N(folder) == "/fake/root" ? ["99.0.100"] : [],
                InstalledFrameworks = (root, _) => N(root) == "/fake/root" ? [Codalus.Rpc.FrameworkVersion.Parse("99.0.0")] : [],
                DirectoryExists = folder => N(folder) == "/fake/root",
            });
            var runtime = new ToolStatus("dotnet-runtime", ".NET runtime for Codalus IDE", true, ToolState.Missing, "helpers") { WantedVersion = "99.0.0", WantedChannel = "99.0", Found = "none" };

            // Its install options described too, so the one that fits is one the runner below runs (winget;
            // dotnet-install into the terminal's own root in the home), not whatever this machine's real .NET makes it:
            // a dotnet in /usr/local/share/dotnet made it Microsoft's .pkg, in the terminal, under sudo.
            var platform = f.Shell.Workbench.Platform;
            f.Shell.DescribeDotnetMachine = () => new DotnetInstallFacts(platform, "/fake/home") { HasWinget = true, ShellDotnet = "/fake/home/.dotnet/dotnet", ShellRoot = "/fake/home/.dotnet" };
            Assert.Equal(InstallKind.Run, (await f.Shell.InstallOptionsAsync(runtime, TestContext.Current.CancellationToken))[0].Kind);
            var then = 0;
            await Within(f, f.Shell.InstallToolAsync(runtime, _ => Task.FromResult(true), (_, _, _, _) => Task.FromResult((0, "installed\n")), () =>
            {
                then++;
                return Task.CompletedTask;
            }), 180, "the install, the hosts started again and the update checked");

            Assert.Equal(1, then);
            Assert.Empty(f.TerminalInstalls);
            Assert.Contains("[setup] Starting the helper processes again.", f.Shell.Workbench.Log.GetText(), StringComparison.Ordinal);
        }
        finally
        {
            foreach (var (name, value) in saved)
            {
                Environment.SetEnvironmentVariable(name, value);
            }
        }
    }

    private static Codalus.Rpc.HostRuntimeMissingException Missing(string folder, string name, string version = "99.0.0-rc.2.1") => new(new Codalus.Rpc.HostRuntimeCheckResult(
        Path.Combine(folder, name), Path.Combine(folder, name + ".runtimeconfig.json"), "/fake/dotnet",
        [new Codalus.Rpc.FrameworkResolution(
            Codalus.Rpc.FrameworkReference.Create(Codalus.Rpc.FrameworkReference.NetCoreApp, Codalus.Rpc.FrameworkVersion.Parse(version), Codalus.Rpc.RollForwardPolicy.Major),
            null,
            [Codalus.Rpc.FrameworkVersion.Parse("10.0.9"), Codalus.Rpc.FrameworkVersion.Parse("10.0.12")])]));
}
