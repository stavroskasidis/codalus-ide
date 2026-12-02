using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Codalus.Debugging;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Build;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.Settings;

namespace Codalus.Shell.Tests;

/// <summary>
/// M14c in the shell (ADR 0039), on samples/Debugging's Sessions.slnx and the real netcoredbg: the Startup Projects page
/// and a compound launch of two projects, a program debugged in the integrated terminal with Detach All, the Roslyn
/// component profile, and Just-In-Time debugging against a stand-in user environment.
/// </summary>
public sealed class DebugSessionsTests
{
    private static int Line(string file, string marker) =>
        Array.FindIndex(File.ReadAllLines(file), l => l.Contains($"// [{marker}]", StringComparison.Ordinal)) + 1;

    private static void SkipWithoutDebugger() =>
        Assert.SkipWhen(DebugAdapterLocator.Resolve() is null && Environment.GetEnvironmentVariable("CI") != "true", "netcoredbg is not installed (eng/get-netcoredbg.sh).");

    private static async Task<string> OpenSessionsAsync(ShellFixture f)
    {
        var folder = f.CopySample("Debugging");
        f.Shell.Trust.Trust(Path.GetDirectoryName(folder)!);
        await f.Shell.OpenSolutionAsync(Path.Combine(folder, "Sessions.slnx"));
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Projects.Count == 4 && f.Shell.Solutions.Progress is { Completed: true }, seconds: 180);
        return folder;
    }

    [AvaloniaFact]
    public async Task Two_startup_projects_from_the_Startup_Projects_page_debug_in_one_session()
    {
        SkipWithoutDebugger();
        await using var f = ShellFixture.Create();
        var folder = await OpenSessionsAsync(f);
        var debuggee = Path.Combine(folder, "Debuggee", "Program.cs");
        var partner = Path.Combine(folder, "Partner", "Program.cs");

        // The page: multiple startup projects, Debuggee and Partner started, Partner first.
        await f.RunAsync("run.configureStartupProjects");
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<StartupProjectsView>().Any());
        var page = f.Shell.Layout.Documents.OfType<SolutionManagementDocument>().Select(d => d.ViewModel).OfType<StartupProjectsViewModel>().Single();
        await ShellFixture.PumpUntil(() => page.Rows.Count == 4);
        page.IsMultiple = true;
        page.Rows.Single(r => r.Name == "Debuggee").Action = StartupAction.Start;
        var partnerRow = page.Rows.Single(r => r.Name == "Partner");
        partnerRow.ActionIndex = 1;
        page.Selected = partnerRow;
        while (page.Rows.IndexOf(partnerRow) > 0)
        {
            page.Move(-1);
        }

        page.Apply();
        Assert.True(f.Shell.Runs.MultipleStartup);
        Assert.Equal(["Partner", "Debuggee"], f.Shell.Runs.StartupTargets.Select(t => Path.GetFileNameWithoutExtension(t.Project)));

        // F5: both build and start; each stops at its breakpoint. One stop shows at a time: when the second program
        // reaches its breakpoint before the first stop is continued, its stop waits and shows as soon as Continue
        // resumes the first program, so the session goes from Stopped to Stopped with a moment of Running between,
        // too short to wait for (a macOS runner missed it and waited on the second stop). The stops are counted instead.
        f.Shell.Debugger.Breakpoints.Toggle(debuggee, Line(debuggee, "print"));
        f.Shell.Debugger.Breakpoints.Toggle(partner, Line(partner, "partner"));
        var stopped = 0;
        f.Shell.Debugger.Stopped += (_, _) => Interlocked.Increment(ref stopped);
        await f.RunAsync("debug.start");
        var stops = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var count = i + 1;
            await ShellFixture.PumpUntil(() => Volatile.Read(ref stopped) >= count && f.Shell.Debugger.State == DebugState.Stopped, seconds: 300);
            var program = Path.GetFileName(Path.GetDirectoryName(f.Shell.Debugger.SelectedFrame?.Source?.Path) ?? string.Empty);
            stops.Add(program);

            // The shell shows this stop, the second as well as the first: the editor opens at its program's line.
            var source = Path.Combine(program, "Program.cs");
            await ShellFixture.PumpUntil(
                () => program.Length > 0 && f.Shell.ActiveEditor?.Model.Path.EndsWith(source, StringComparison.OrdinalIgnoreCase) == true,
                describe: () => $"the editor to show {source} (active: {f.Shell.ActiveEditor?.Model.Path ?? "none"})");
            if (i == 0)
            {
                // The Processes window lists both programs of the session.
                f.Shell.Layout.ShowToolWindow(ProcessesViewModel.ToolWindowId);
                await ShellFixture.PumpUntil(() => f.Shell.ProcessesWindow.Rows.Count == 2);
                Assert.Contains(f.Shell.ProcessesWindow.Rows, r => r.Kind == "Launched");
                Assert.False(f.Shell.ProcessesWindow.CanDetach);
            }

            await ShellFixture.PumpUntil(() => Equals(f.Shell.Workbench.Context.GetValue("debugStopped"), true)); // the command's enablement
            await f.RunAsync("debug.continue");
        }

        Assert.Equal(["Debuggee", "Partner"], stops.Order());
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Idle, seconds: 120);
        Assert.Equal(2, Volatile.Read(ref stopped)); // each program stopped once
        // The whole Debug Console when a line is missing: under the Codalus debugger on Linux both adapters sent their
        // "exited" event and Debuggee's line wasn't there (CI, run 40879387674), and the message cut the text short.
        var log = f.Shell.DebugLog.GetText();
        Assert.True(log.Contains("[Partner] The program has exited with code", StringComparison.Ordinal) && log.Contains("[Debuggee] The program has exited with code", StringComparison.Ordinal),
            "Each program's exit is in the Debug Console:\n" + log);

        // #648: each line a program wrote starts with its name, and the console's picker shows one program's output alone,
        // the session's own lines with it.
        // A line of its own, ended by \r\n on Windows (CI, run 46795577392).
        Assert.True(
            Regex.IsMatch(log, @"(?m)^\[Partner\] partner says partner\r?$") && Regex.IsMatch(log, @"(?m)^\[Debuggee\] total="),
            "Each program's lines start with its name in the Debug Console:\n" + log);
        f.Shell.Layout.ShowToolWindow(DebugConsoleViewModel.ToolWindowId);
        var console = f.Shell.DebugConsole;
        await ShellFixture.PumpUntil(() => console.ShowsPrograms && f.Window.GetVisualDescendants().OfType<DebugConsoleView>().Any());
        Assert.Equal(["Debuggee", "Partner"], console.Programs.Where(p => !p.IsAll).Select(p => p.Name).Order());
        var view = f.Window.GetVisualDescendants().OfType<DebugConsoleView>().Single();
        console.Selected = console.Programs.Single(p => p.Name == "Partner");
        await ShellFixture.PumpUntil(
            () => view.Text.Contains("partner says partner", StringComparison.Ordinal) && view.Text.Contains("The program has exited with code", StringComparison.Ordinal),
            describe: () => "Partner's view:\n" + view.Text);
        Assert.DoesNotContain("total=", view.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("[Partner]", view.Text, StringComparison.Ordinal);
        console.Clear();
        await ShellFixture.PumpUntil(() => !console.ShowsPrograms && console.Selected.IsAll);

        // Saved with the solution: reopening it brings the startup projects back.
        f.Shell.SaveEditorSession();
        await f.Shell.CloseSolutionAsync();
        f.Shell.Runs.Load(null, null);
        Assert.False(f.Shell.Runs.MultipleStartup);
        await f.Shell.OpenSolutionAsync(Path.Combine(folder, "Sessions.slnx"));
        await ShellFixture.PumpUntil(() => f.Shell.Runs.MultipleStartup, seconds: 60);
        Assert.Equal(["Partner", "Debuggee"], f.Shell.Runs.StartupTargets.Select(t => Path.GetFileNameWithoutExtension(t.Project)));
    }

    [AvaloniaFact]
    public async Task A_console_app_debugged_in_the_terminal_takes_input_and_runs_on_after_Detach_All()
    {
        SkipWithoutDebugger();
        await using var f = ShellFixture.Create();
        // The Codalus debugger (M54b, the debug-codalus shard) starts it in the terminal on macOS too.
        Assert.SkipWhen(OperatingSystem.IsMacOS() && !f.Shell.Debugger.UsesCodalusAdapter, "netcoredbg can't attach to a program held at startup on macOS (0x80004005, found on the Mac); the shell uses the Debug Console there.");
        var folder = f.CopySample("Debugging");
        var properties = Path.Combine(folder, "Debuggee", "Properties");
        Directory.CreateDirectory(properties);
        await File.WriteAllTextAsync(Path.Combine(properties, "launchSettings.json"), """
            { "profiles": { "Read": { "commandName": "Project", "commandLineArgs": "--read" } } }
            """, TestContext.Current.CancellationToken);
        f.Shell.Trust.Trust(Path.GetDirectoryName(folder)!);
        await f.Shell.OpenSolutionAsync(Path.Combine(folder, "Debugging.slnx"));
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Projects.Count == 1 && f.Shell.Solutions.Progress is { Completed: true }, seconds: 120);
        await f.Shell.Workbench.Settings.SetAsync(ShellHost.DebugConsoleSetting, "integratedTerminal", SettingScope.User, CancellationToken.None);
        var program = Path.Combine(folder, "Debuggee", "Program.cs");
        f.Shell.Debugger.Breakpoints.Toggle(program, Line(program, "loop"));

        await f.RunAsync("debug.start");
        await ShellFixture.PumpUntil(() => f.Shell.DebugTerminal.Last is not null, seconds: 300);
        var session = f.Shell.DebugTerminal.Last!;
        await ShellFixture.PumpUntil(() => f.Shell.TerminalWindow.Tabs.Any(t => t.Primary == session));
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.Processes is [{ Kind: DebugProcess.Terminal, Id: not null }], seconds: 120);
        session.Write("typed in the terminal\r");
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Stopped, seconds: 120);
        string Screen()
        {
            lock (session.Terminal.SyncRoot)
            {
                return string.Join('\n', Enumerable.Range(0, session.Terminal.TotalRows).Select(i => session.Terminal.GetRow(i).GetText()));
            }
        }

        await ShellFixture.PumpUntil(() => Screen().Contains("echo: typed in the terminal", StringComparison.Ordinal)); // drawn after the stop, at times
        await ShellFixture.PumpUntil(() => Equals(f.Shell.Workbench.Context.GetValue("debugCanDetach"), true));
        Assert.True(f.Shell.Workbench.Commands.IsEnabled("debug.detachAll"));

        // After Detach All the program never ended on Linux arm64 under the Codalus debugger (PR #289's run
        // 41635351447), with nothing said: the failure says whether it's still there and how (stopped, still traced), and
        // what the terminal and the Debug Console show, to tell a program left stopped from an exit the terminal missed.
        var id = f.Shell.Debugger.Processes is [{ Id: { } pid }] ? pid : (int?)null;
        await f.RunAsync("debug.detachAll");
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Idle, seconds: 60);
        await ShellFixture.PumpUntil(() => session.ExitCode is not null, seconds: 120,
            describe: () => $"the program ({id}) after Detach All: {ProcessState(id)}; terminal:\n{Screen()}\nDebug Console:\n{f.Shell.DebugLog.GetText()}");
        Assert.True(session.ExitCode == 15, $"exit code {session.ExitCode}; terminal:\n{Screen()}\nDebug Console:\n{f.Shell.DebugLog.GetText()}");
        Assert.Contains("done", Screen(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether a process is still there, and on Linux its state and tracer (<c>/proc/[pid]/status</c>): "t (tracing stop)"
    /// or a tracer left is a program a debugger didn't let go of (failure messages).
    /// </summary>
    private static string ProcessState(int? id)
    {
        if (id is not { } pid)
        {
            return "no process id";
        }

        try
        {
            if (OperatingSystem.IsLinux())
            {
                var status = File.ReadAllLines($"/proc/{pid}/status");
                return string.Join(", ", status.Where(l => l.StartsWith("State:", StringComparison.Ordinal) || l.StartsWith("TracerPid:", StringComparison.Ordinal)).Select(l => l.Replace('\t', ' ')));
            }

            using var process = System.Diagnostics.Process.GetProcessById(pid);
            return process.HasExited ? "exited" : "running";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return "gone (" + ex.GetType().Name + ")";
        }
    }

    [AvaloniaFact]
    public async Task F5_on_a_source_generator_runs_the_compiler_on_its_target_and_stops_in_the_generator()
    {
        SkipWithoutDebugger();
        await using var f = ShellFixture.Create();
        var folder = await OpenSessionsAsync(f);
        var generator = Path.Combine(folder, "Generator", "HelloGenerator.cs");
        f.Shell.SetStartupProject(Path.Combine(folder, "Generator", "Generator.csproj"));
        f.Shell.Debugger.Breakpoints.Toggle(generator, Line(generator, "generate"));

        await f.RunAsync("debug.start");
        try
        {
            await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Stopped
                || f.Shell.Workbench.Notifications.Items.Any(n => n.Message.StartsWith("Could not start debugging", StringComparison.Ordinal)), seconds: 400);
        }
        catch (Xunit.Sdk.FailException)
        {
            Assert.Fail($"The generator didn't stop. State {f.Shell.Debugger.State}; build: {f.Shell.Builds.LastBuild?.Result}\nDebug Console:\n{f.Shell.DebugLog.GetText()}");
        }

        Assert.True(f.Shell.Debugger.State == DebugState.Stopped, string.Join(" | ", f.Shell.Workbench.Notifications.Items.Select(n => n.Message)) + "\n" + f.Shell.DebugLog.GetText());
        Assert.Equal(generator, f.Shell.Debugger.SelectedFrame?.Source?.Path, ignoreCase: OperatingSystem.IsWindows());
        Assert.Contains("csc.dll", f.Shell.DebugLog.GetText(), StringComparison.Ordinal);
        f.Shell.Layout.ShowToolWindow(VariablesViewModel.LocalsWindowId, focus: false); // shown, as it reads nothing at a stop while hidden (M56)
        await ShellFixture.PumpUntil(() => f.Shell.Locals.Roots.Any(r => r.Name == "list" && r.Value.Contains("Customer", StringComparison.Ordinal)));
        await f.RunAsync("debug.stop");
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Idle, seconds: 60);
    }

    private sealed class StandInEnvironment : IUserEnvironment
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);

        public string Description => "a test's stand-in environment";

        public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> names) =>
            Values.Where(p => names.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

        public void Write(IReadOnlyDictionary<string, string?> values)
        {
            foreach (var (name, value) in values)
            {
                if (value is null)
                {
                    Values.Remove(name);
                }
                else
                {
                    Values[name] = value;
                }
            }
        }
    }

    [AvaloniaFact]
    public async Task Just_In_Time_debugging_offers_a_crashed_programs_dump()
    {
        await using var f = ShellFixture.Create();
        var environment = new StandInEnvironment();
        var dumps = Path.Combine(f.UserData, "crash-dumps");
        f.Shell.Jit = new JitDebugging(environment, dumps);

        // The dialog says what changes; Turn On registers in the stand-in environment only.
        var configuring = f.Shell.ConfigureJitDebuggingAsync();
        await ShellFixture.PumpUntil(() => f.Shell.Dialogs.IsOpen);
        Assert.Contains("a test's stand-in environment", f.Shell.Dialogs.Message, StringComparison.Ordinal);
        f.Shell.Dialogs.Accept();
        await configuring;
        Assert.True(f.Shell.Jit.IsRegistered);

        // A program that crashes with those variables writes a dump, and the shell offers it.
        var folder = f.CopySample("Debugging");
        var build = RunDotnet(["build", Path.Combine(folder, "Debugging.slnx"), "-nologo", "-v", "quiet"], null);
        Assert.True(build.Code == 0, build.Output);
        var crash = RunDotnet(["exec", Path.Combine(folder, "Debuggee", "bin", "Debug", "net11.0", "Debuggee.dll"), "--crash"], environment.Values);
        Assert.NotEqual(0, crash.Code);
        Assert.True(Directory.GetFiles(dumps, "*.dmp").Length == 1, $"the program wrote a dump into {dumps}:\n{crash.Output}\nVariables: {string.Join(", ", environment.Values)}");
        try
        {
            await ShellFixture.PumpUntil(() => f.Shell.Workbench.Notifications.Items.Any(n => n.Message.Contains("crashed and wrote a dump", StringComparison.Ordinal)), seconds: 120);
        }
        catch (Xunit.Sdk.FailException)
        {
            Assert.Fail($"No crash notification. Notifications: {string.Join(" | ", f.Shell.Workbench.Notifications.Items.Select(n => n.Message))}\nLog:\n{f.Shell.Workbench.Log.GetText()}");
        }

        var notification = f.Shell.Workbench.Notifications.Items.First(n => n.Message.Contains("crashed and wrote a dump", StringComparison.Ordinal));
        f.Shell.Workbench.Notifications.Choose(notification, "Open Dump");
        await ShellFixture.PumpUntil(() => f.Window.GetVisualDescendants().OfType<DumpView>().Any(), seconds: 120);

        await f.Shell.ConfigureJitDebuggingAsync("off");
        Assert.False(f.Shell.Jit.IsRegistered);
        Assert.Empty(environment.Values);
    }

    private static (int Code, string Output) RunDotnet(IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? environment)
    {
        var start = new System.Diagnostics.ProcessStartInfo("dotnet", arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.Result + error.Result);
    }
}
