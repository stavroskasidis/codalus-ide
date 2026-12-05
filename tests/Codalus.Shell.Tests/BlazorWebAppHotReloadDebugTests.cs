using Avalonia.Headless.XUnit;
using Codalus.Debugging;
using Codalus.Workbench.Build;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.Settings;
using Codalus.Workbench.Node;

namespace Codalus.Shell.Tests;

/// <summary>
/// #75, the maintainer's 0.6 request: F5 on a Blazor Web App (samples/BlazorHosted) with Hot Reload while debugging runs
/// the server under <c>dotnet watch</c>, attaches netcoredbg to the app it starts and debugs the page in a headless
/// Chromium browser under vscode-js-debug, in one session. An edit to a WebAssembly component runs in the browser under
/// the debugger; the server refuses it, and says so; an edit that needs a restart restarts the app, and debugging follows
/// it without leaving the old server holding the port (Linux and macOS, when it was stopped at a breakpoint). Under the
/// Codalus debugger F5 launches the server instead, with the IDE as the browser refresh server, and both the server and
/// the page take edits (ADR 0090). Needs Chrome, Edge or Chromium and netcoredbg: skipped without them locally, failing
/// in CI.
/// </summary>
public sealed class BlazorWebAppHotReloadDebugTests
{
    private static string SharedCache => Path.Combine(Path.GetTempPath(), "codalus-test-node-cache");

    private static int Line(string file, string marker) =>
        Array.FindIndex(File.ReadAllLines(file), l => l.Contains($"// [{marker}]", StringComparison.Ordinal)) + 1;

    /// <summary>The server's port, outside the ephemeral range (<see cref="Codalus.Tests.TestPorts"/>): an OS-picked one was held by another connection when the server first bound it (Linux CI, run 43636497934).</summary>
    private static int FreePort() => Codalus.Tests.TestPorts.Free();

    /// <summary>
    /// The dotnet watch cases are netcoredbg's, the fallback's (the Codalus debugger launches the server, ADR 0090): they
    /// choose it, as a user does, for as long as it ships (ADR 0094).
    /// </summary>
    private static async Task UnderNetcoredbgAsync(ShellFixture f)
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable(DebugService.AdapterVariable) == DebugService.CodalusAdapter, "CODALUS_DEBUG_ADAPTER chooses the Codalus debugger over the setting.");
        await f.Shell.Workbench.Settings.SetAsync(ShellHost.DebugAdapterSetting, DebugService.NetcoredbgAdapter, SettingScope.User, CancellationToken.None);
        Assert.False(f.Shell.Debugger.UsesCodalusAdapter);
    }

    private static void SkipWithoutPrerequisites()
    {
        Assert.SkipWhen(NodeRuntime.Platform is null, "No Node.js build for this platform.");
        Assert.SkipWhen(Browsers.Find() is null && Environment.GetEnvironmentVariable("CI") != "true", "No Chrome, Edge or Chromium is installed.");
        Assert.SkipWhen(DebugAdapterLocator.Resolve() is null && Environment.GetEnvironmentVariable("CI") != "true", "netcoredbg is not installed (eng/get-netcoredbg.sh).");
    }

    /// <summary>The sample on a free port, open, its server the startup project, Hot Reload while debugging on.</summary>
    private static async Task<(ShellFixture F, string Folder, string Counter)> OpenAsync(bool sdk10 = false)
    {
        Environment.SetEnvironmentVariable(ShellHost.NodeCacheVariable, SharedCache);
        Environment.SetEnvironmentVariable(Browsers.HeadlessVariable, "1");
        var f = ShellFixture.Create();
        var folder = f.CopySample("BlazorHosted");
        if (sdk10)
        {
            // As the maintainer's app: SDK 11's browser tools aren't supported yet (BrowserHotReload.UnsupportedReason).
            await File.WriteAllTextAsync(Path.Combine(folder, "global.json"), "{\"sdk\":{\"version\":\"10.0.100\",\"rollForward\":\"latestFeature\"}}", TestContext.Current.CancellationToken);
        }

        var settings = Path.Combine(folder, "BlazorHosted", "Properties", "launchSettings.json");
        await File.WriteAllTextAsync(settings, (await File.ReadAllTextAsync(settings, TestContext.Current.CancellationToken))
            .Replace("5274", FreePort().ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal), TestContext.Current.CancellationToken);
        f.Shell.Trust.Trust(Path.GetDirectoryName(folder)!);
        await f.Shell.OpenSolutionAsync(Path.Combine(folder, "BlazorHosted.slnx"));
        await ShellFixture.PumpUntil(() => f.Shell.Solutions.Projects.Count == 2 && f.Shell.Solutions.Progress is { Completed: true }, seconds: 180);

        // The client comes first in the solution: the server is the default startup project (task #90).
        Assert.Equal(Path.Combine(folder, "BlazorHosted", "BlazorHosted.csproj"), f.Shell.Runs.StartupProject);
        await f.Shell.Workbench.Settings.SetAsync(ShellHost.DebugHotReloadSetting, true, Workbench.Settings.SettingScope.User, CancellationToken.None);

        // Built before F5, which then finds it up to date: the first stop's wait is the launch's, not the build's too. Under
        // load F5's build took 9 min 29 s of that wait's 600 s, and dotnet watch started 10 s before it ran out (Windows, a
        // stress run with 18 of 20 cores busy, on develop ec86e826, 2026-11-21; the build output said so).
        Assert.True(await f.Shell.BuildAsync(Codalus.Projects.Protocol.BuildTargets.Build, null), f.Shell.Builds.Channel.GetText());
        return (f, folder, Path.Combine(folder, "BlazorHosted.Client", "Pages", "Counter.razor"));
    }

    private static string Diagnostics(ShellFixture f) =>
        $"Debugger: {f.Shell.Debugger.State}; dotnet watch's session: {f.Shell.WatchedServerDebugSession?.State.ToString() ?? "none"}"
        // Why a follow never found the next server (Windows CI, run 41939076255: it served, and no attach was tried).
        + $"; the wait for the server saw: {f.Shell.WatchedServerWait ?? "nothing"}"
        + (f.Shell.DebugEdits.Browser?.Server is { } pages ? $"; pages open: {pages.Pages}, connections: {pages.Connections}" : string.Empty)
        // What the status bar says of the last edit: the page's edit was never applied on macOS CI (run 41621106416; TODO(issue):
        // what the browser refresh server sent and got back for each edit).
        + $"; the status bar: '{f.Shell.Workbench.StatusBar.GetItems(Workbench.StatusBar.StatusBarAlignment.Left).SingleOrDefault(i => i.Id == "codalus.hotReload")?.Text}'.\n"
        + "Debug Console:\n" + f.Shell.DebugLog.GetText() + "\nRun output:\n" + (f.Shell.HotReloadProgram?.Channel?.GetText() ?? f.Shell.Workbench.Output.Channels.FirstOrDefault(c => c.Name.StartsWith("Run: ", StringComparison.Ordinal))?.GetText())
        // What F5 waited for before dotnet watch started: under load, a first stop that timed out at 600 s had dotnet watch
        // started only 10 s before it (Windows, a stress run on develop ec86e826, 2026-11-21), and nothing said whether
        // the build before it or the build host's answers took the time. The processes say how long each has run.
        + "\nBuild output (the end):\n" + Tail(f.Shell.Builds.Channel.GetText(), 2000)
        + "\nBuild Host log (the end):\n" + Tail(f.Shell.Workbench.Output.Channels.FirstOrDefault(c => c.Id == "codalus.buildhost")?.GetText() ?? "(no Build Host channel)", 3000)
        + "\nThe IDE's child processes:\n" + Infrastructure.SmokeTest.ChildProcesses();

    /// <summary>
    /// The page turned its Hot Reload off: SDK 11's initializer (Microsoft.NET.Sdk.WebAssembly.HotReload.lib.module.js)
    /// gives its request for /_framework/dotnet-browser-tools/hot-reload-settings.json 5 seconds, then aborts it and
    /// never applies an edit. On Windows CI (run 47496175622) it was aborted 5.0 s after the script loaded, 0.15 s before
    /// the WebAssembly runtime was ready, with the browser and the server running: the request apparently waited behind
    /// the page's boot downloads. Said first, so the failure names it instead of looking like a lost update.
    /// </summary>
    private static string PageHotReloadOff(ShellFixture f) =>
        f.Shell.DebugLog.GetText().Contains("Unable to read Hot Reload browser tools settings", StringComparison.Ordinal)
            ? "The page turned Hot Reload off: its request for the Hot Reload settings didn't finish within the SDK's 5 seconds (docs/ci-flakes.md). "
            : string.Empty;

    private static string Tail(string text, int length) => text.Length <= length ? text : text[^length..];

    /// <summary>
    /// A failure's diagnostics on the standard error at once: on macOS CI the session never followed dotnet watch's
    /// restart, the fixture's disposal then hung, and the hang dump came without the failure (run 40920415026).
    /// </summary>
    private static async Task ReportingAsync(ShellFixture f, Func<Task> test)
    {
        try
        {
            await test();
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"[BlazorWebAppHotReloadDebugTests] failed: {ex.Message}\n{Diagnostics(f)}");
            throw;
        }
    }

    private static async Task<StopInfo> NextStopAsync(ShellFixture f, StopInfo? previous, int seconds)
    {
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Stopped && f.Shell.Debugger.CurrentStop is { } stop && !ReferenceEquals(stop, previous)
            && f.Shell.Debugger.Frames.Count > 0, seconds, describe: () => "The session didn't stop. " + Diagnostics(f));
        return f.Shell.Debugger.CurrentStop!;
    }

    private static string ThreadName(ShellFixture f, StopInfo stop) => f.Shell.Debugger.Threads.FirstOrDefault(t => t.Id == stop.ThreadId)?.Name ?? "?";

    private static bool IsRunning(int processId) => WatchedServer.IsRunning(processId);

    private static async Task StopAndCheckAsync(ShellFixture f, int server)
    {
        f.Shell.Debugger.Breakpoints.Clear();
        await f.RunAsync("debug.stop");
        await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Idle && f.Shell.Runs.Running.Count == 0 && f.Shell.WatchedServerDebugSession is null,
            seconds: 120, describe: () => Diagnostics(f));
        await ShellFixture.PumpUntil(() => !IsRunning(server), seconds: 30, describe: () => $"The server (process {server}) still runs. " + Diagnostics(f));
    }

    [AvaloniaFact]
    public async Task F5_attaches_to_the_server_dotnet_watch_runs_and_a_webassembly_edit_applies_while_debugged()
    {
        SkipWithoutPrerequisites();
        var (f, _, counter) = await OpenAsync();
        await using (f)
        {
            try
            {
                await UnderNetcoredbgAsync(f);
                var initialized = Line(counter, "initialized");
                f.Shell.Debugger.Breakpoints.Toggle(counter, initialized);
                await f.RunAsync("debug.start");

                // 1. The server prerenders the page: netcoredbg, attached to the app dotnet watch started, stops there.
                var first = await NextStopAsync(f, null, 600);
                Assert.True(f.Shell.Debugger.IsCompound, Diagnostics(f));
                Assert.False(f.Shell.Debugger.IsAttached); // the session owns the server: Stop ends it, Restart works
                Assert.DoesNotContain("Browser:", ThreadName(f, first), StringComparison.Ordinal);
                Assert.Equal("0", (await f.Shell.Debugger.EvaluateAsync("currentCount", "watch", TestContext.Current.CancellationToken)).Result);
                var watch = f.Shell.HotReloadProgram;
                Assert.NotNull(watch);
                var server = f.Shell.Debugger.ProcessId!.Value;
                Assert.Equal(server, f.Shell.WatchedServerDebugSession?.ProcessId);
                Assert.NotEqual(watch.ProcessId, server); // the app, not dotnet watch
                Assert.Equal(true, f.Shell.Workbench.Context.GetValue("hotReloadRunning")); // Apply Code Changes works while debugging

                // 2. The page: the component again, in WebAssembly.
                await f.Shell.Debugger.ContinueAsync();
                var second = await NextStopAsync(f, first, 300);
                Assert.StartsWith("Browser:", ThreadName(f, second), StringComparison.Ordinal);
                f.Shell.Debugger.Breakpoints.Clear();
                await f.RunAsync("debug.continue");
                await ShellFixture.PumpUntil(() => f.Shell.Debugger.State == DebugState.Running);

                // 3. The tick, every half second, now adds 1000: the browser runs the change under the debugger, while the
                // server's runtime refuses it (netcoredbg is attached) and keeps running the same process.
                var editor = await f.Shell.OpenFileAsync(counter, preview: false, null);
                await ShellFixture.PumpUntil(() => editor?.Controller is not null);
                var offset = editor!.Model.Text.Text.IndexOf("return 1;", StringComparison.Ordinal);
                editor.Model.Text.Replace(offset, "return 1;".Length, "return 1000;");
                await f.RunAsync("run.applyCodeChanges");
                await ShellFixture.PumpUntil(() => watch.HotReload!.UpdatesRefused, seconds: 120, describe: () => Diagnostics(f));
                Assert.Equal(0, watch.HotReload!.Restarts);
                Assert.Equal(server, f.Shell.Debugger.ProcessId);
                await ShellFixture.PumpUntil(() => f.Shell.DebugLog.GetText().Contains("keeps the code it started with", StringComparison.Ordinal), seconds: 30, describe: () => Diagnostics(f));
                Assert.Contains("sent to the browser", f.Shell.Workbench.StatusBar.GetItems(Workbench.StatusBar.StatusBarAlignment.Left).Single(i => i.Id == "codalus.hotReload").Text, StringComparison.Ordinal);

                // The browser applies the update on its own, and dotnet watch doesn't report it (SDK 11 says "applied" only
                // when every client applied it): the tick is looked at until it runs the edit.
                var tickLine = Line(counter, "tick");
                var previous = second;
                var ticks = 0;
                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(90);
                while (true)
                {
                    f.Shell.Debugger.Breakpoints.Toggle(counter, tickLine);
                    var tick = await NextStopAsync(f, previous, 120);
                    previous = tick;
                    Assert.StartsWith("Browser:", ThreadName(f, tick), StringComparison.Ordinal);
                    ticks = int.Parse((await f.Shell.Debugger.EvaluateAsync("ticks", "watch", TestContext.Current.CancellationToken)).Result, System.Globalization.CultureInfo.InvariantCulture);
                    if (ticks >= 1000 || DateTime.UtcNow > deadline)
                    {
                        break;
                    }

                    f.Shell.Debugger.Breakpoints.Clear();
                    await f.RunAsync("debug.continue");
                    await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
                }

                Assert.True(ticks >= 1000, $"ticks is {ticks}: the edit didn't run. " + PageHotReloadOff(f) + Diagnostics(f));

                // 4. The edited file's breakpoints left the server (it runs older code there); the page binds them.
                var state = f.Shell.Debugger.Breakpoints.StateOf(f.Shell.Debugger.Breakpoints.At(counter, tickLine)!);
                Assert.True(state is { Verified: true } || state?.Message == ShellHost.StaleServerBreakpoint, $"The breakpoint's state: {state}");

                // 5. Stop ends the browser, dotnet watch and the server.
                await StopAndCheckAsync(f, server);
            }
            finally
            {
                Environment.SetEnvironmentVariable(Browsers.HeadlessVariable, null);
            }
        }
    }

    /// <summary>
    /// ADR 0090, the maintainer's report on their app (SDK 10.0.303): under the Codalus debugger F5 launches the server
    /// itself, with no dotnet watch, and the IDE is the browser refresh server the SDK's middleware points the page at.
    /// An edit to the server applies in place, in the same process; an edit to a WebAssembly component applies to the
    /// server's copy and in the browser, whose agent answers, and the page runs it. The page's runtime can apply at least
    /// what the session limits edits to.
    /// </summary>
    [AvaloniaFact]
    public async Task Under_the_Codalus_debugger_F5_launches_the_server_and_edits_apply_to_it_and_to_the_page()
    {
        // The debug-netcoredbg shard runs this class with every session under netcoredbg, where the two tests above are.
        Assert.SkipWhen(Environment.GetEnvironmentVariable(DebugService.AdapterVariable) == DebugService.NetcoredbgAdapter, "CODALUS_DEBUG_ADAPTER chooses netcoredbg over the setting.");
        SkipWithoutPrerequisites();
        var (f, folder, counter) = await OpenAsync(sdk10: true);
        await using (f)
        {
            try
            {
                await ReportingAsync(f, () => LaunchedServerAndPageAsync(f, folder, counter));
            }
            finally
            {
                Environment.SetEnvironmentVariable(Browsers.HeadlessVariable, null);
            }
        }
    }

    /// <summary>
    /// Whether the debugged server answers the page's address, asked from the test: on Linux arm64 CI the browser began
    /// loading /counter and nothing came back for 10 minutes, while the server, under the Codalus debugger, ran on (PR
    /// #325's run 43131131250; docs/ci-flakes.md). It tells a server that doesn't answer from a browser that never got
    /// or took its answer. TODO(issue)
    /// </summary>
    private static string Answers(string url)
    {
        using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using var response = http.GetAsync(url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            return $"{url} answered {(int)response.StatusCode} in {watch.ElapsedMilliseconds} ms";
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            return $"{url} didn't answer: {ex.GetType().Name} after {watch.ElapsedMilliseconds} ms ({ex.Message})";
        }
    }

    private static async Task LaunchedServerAndPageAsync(ShellFixture f, string folder, string counter)
    {
        await f.Shell.Workbench.Settings.SetAsync(ShellHost.DebugAdapterSetting, DebugService.CodalusAdapter, Workbench.Settings.SettingScope.User, CancellationToken.None);
        var settings = await File.ReadAllTextAsync(Path.Combine(folder, "BlazorHosted", "Properties", "launchSettings.json"), TestContext.Current.CancellationToken);
        var url = System.Text.RegularExpressions.Regex.Match(settings, "http://localhost:[0-9]+").Value;
        await f.RunAsync("debug.start");
        await ShellFixture.PumpUntil(() => f.Shell.DebugEdits.IsActive && f.Shell.Debugger.State == DebugState.Running && f.Shell.Debugger.IsCompound
            && f.Shell.DebugEdits.Browser?.Server is { Pages: > 0 }, seconds: 600, describe: () => Diagnostics(f) + "; " + Answers(url + "/counter"));
        Assert.Null(f.Shell.HotReloadProgram); // no dotnet watch
        Assert.Null(f.Shell.WatchedServerDebugSession);
        var server = f.Shell.Debugger.ProcessId!.Value;

        // What the page's runtime can apply covers what the session limits every edit to.
        var browser = f.Shell.DebugEdits.Browser!;
        // The page connects before its WebAssembly runtime starts: until then its agent answers with an error ("!…").
        string? reported = null;
        await ShellFixture.PumpUntil(() =>
        {
            reported = browser.Server!.CapabilitiesAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            return reported is { Length: > 0 } && !reported.StartsWith('!');
        }, seconds: 120, describe: () => $"The page answered '{reported}'. " + Diagnostics(f));
        // Except the one it applies without reporting it, which the tick's edit below needs (an async method without an await).
        var missing = browser.Capabilities!.Except([.. reported!.Split(' ', StringSplitOptions.RemoveEmptyEntries), BrowserHotReload.ImpliedCapability], StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, $"The page's runtime can't apply {string.Join(", ", missing)}; it reported '{reported}'.");

        // 1. The server, in place, in the same process.
        using var http = new HttpClient();
        Assert.Equal("hello from the server", await http.GetStringAsync(url + "/api/greeting", TestContext.Current.CancellationToken));
        var greeting = Path.Combine(folder, "BlazorHosted", "Greeting.cs");
        var editor = await f.Shell.OpenFileAsync(greeting, preview: false, null);
        await ShellFixture.PumpUntil(() => editor?.Controller is not null);
        var offset = editor!.Model.Text.Text.IndexOf("hello from the server", StringComparison.Ordinal);
        editor.Model.Text.Replace(offset, "hello from the server".Length, "edited on the server");
        await f.RunAsync("run.applyCodeChanges");
        var answer = string.Empty;
        await ShellFixture.PumpUntil(() =>
        {
            answer = http.GetStringAsync(url + "/api/greeting", TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            return answer == "edited on the server";
        }, seconds: 120, describe: () => $"The server answered '{answer}'. " + Diagnostics(f));
        Assert.Equal(server, f.Shell.Debugger.ProcessId);

        // 2. The page: the tick, every half second, now adds 1000, and the browser's agent says it applied it. (Only an edit
        // to code that runs in the browser says "server and browser": the server-only edit above didn't, so this status is
        // this edit's. A page slow to answer says it later.)
        var counterEditor = await f.Shell.OpenFileAsync(counter, preview: false, null);
        await ShellFixture.PumpUntil(() => counterEditor?.Controller is not null);
        offset = counterEditor!.Model.Text.Text.IndexOf("return 1;", StringComparison.Ordinal);
        counterEditor.Model.Text.Replace(offset, "return 1;".Length, "return 1000;");
        await f.RunAsync("run.applyCodeChanges");
        await ShellFixture.PumpUntil(() => f.Shell.Workbench.StatusBar.GetItems(Workbench.StatusBar.StatusBarAlignment.Left).Single(i => i.Id == "codalus.hotReload").Text
            .Contains("(server and browser)", StringComparison.Ordinal), seconds: 120, describe: () => Diagnostics(f));

        // The page runs it. The breakpoint stops before the line runs, so a stop can read the count the old code left: the
        // tick is looked at until the edited line has run (the Mac's full run read 1 at the first stop, the page still
        // applying the edit, run of 2026-10-30).
        var ticks = 0;
        StopInfo? previous = null;
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(120);
        while (true)
        {
            f.Shell.Debugger.Breakpoints.Toggle(counter, Line(counter, "tick"));
            var tick = await NextStopAsync(f, previous, 120);
            previous = tick;
            Assert.StartsWith("Browser:", ThreadName(f, tick), StringComparison.Ordinal);
            ticks = int.Parse((await f.Shell.Debugger.EvaluateAsync("ticks", "watch", TestContext.Current.CancellationToken)).Result, System.Globalization.CultureInfo.InvariantCulture);
            if (ticks >= 1000 || DateTime.UtcNow > deadline)
            {
                break;
            }

            f.Shell.Debugger.Breakpoints.Clear();
            await f.RunAsync("debug.continue");
            await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        }

        Assert.True(ticks >= 1000, $"ticks is {ticks} after 120 s: the page didn't run the edit. " + Diagnostics(f));
        Assert.DoesNotContain(f.Shell.Workbench.Notifications.Items, n => n.Message.Contains("the browser couldn't apply it", StringComparison.Ordinal));

        await StopAndCheckAsync(f, server);
    }

    [AvaloniaFact]
    public async Task A_rude_edit_while_stopped_on_the_server_restarts_the_app_and_debugging_follows_it()
    {
        // The case that orphans the server without the detach: held at a breakpoint, it can't run its SIGTERM handler,
        // and `dotnet run` waits for it while dotnet watch starts the next server, which can't bind the port.
        SkipWithoutPrerequisites();
        var (f, _, counter) = await OpenAsync();
        await using (f)
        {
            try
            {
                await UnderNetcoredbgAsync(f);
                await ReportingAsync(f, () => RudeEditAsync(f, counter));
            }
            finally
            {
                Environment.SetEnvironmentVariable(Browsers.HeadlessVariable, null);
            }
        }
    }

    private static async Task RudeEditAsync(ShellFixture f, string counter)
    {
        var initialized = Line(counter, "initialized");
        f.Shell.Debugger.Breakpoints.Toggle(counter, initialized);
        await f.RunAsync("debug.start");
        var first = await NextStopAsync(f, null, 600);
        Assert.DoesNotContain("Browser:", ThreadName(f, first), StringComparison.Ordinal);
        var watch = f.Shell.HotReloadProgram!;
        var server = f.Shell.Debugger.ProcessId!.Value;

        // A field's type changes: a rude edit, which dotnet watch restarts the app for (--non-interactive).
        var editor = await f.Shell.OpenFileAsync(counter, preview: false, null);
        await ShellFixture.PumpUntil(() => editor?.Controller is not null);
        var offset = editor!.Model.Text.Text.IndexOf("private int ticks;", StringComparison.Ordinal);
        editor.Model.Text.Replace(offset, "private int ticks;".Length, "private long ticks;");
        await f.RunAsync("run.applyCodeChanges");

        await ShellFixture.PumpUntil(() => watch.HotReload!.Restarts >= 1, seconds: 180, describe: () => Diagnostics(f));
        await ShellFixture.PumpUntil(() => !IsRunning(server), seconds: 60, describe: () => $"The old server (process {server}) still runs. " + Diagnostics(f));

        // The new server serves on the same port, and the session attached to it: the breakpoint stops it again
        // as it prerenders the page the session opened again.
        var again = await NextStopAsync(f, first, 300);

        // How long the follow waited, on the detach branch (7 to 8 s on macOS): its timings, when it says them.
        foreach (var line in f.Shell.DebugLog.GetText().Split('\n').Where(l => l.Contains(" took ", StringComparison.Ordinal)))
        {
            await Console.Error.WriteLineAsync("[BlazorWebAppHotReloadDebugTests] " + line);
        }
        var restarted = f.Shell.Debugger.ProcessId!.Value;
        Assert.NotEqual(server, restarted);
        Assert.Equal(restarted, f.Shell.WatchedServerDebugSession?.ProcessId);
        Assert.True(f.Shell.Debugger.IsCompound);
        Assert.DoesNotContain("Browser:", ThreadName(f, again), StringComparison.Ordinal);
        Assert.Contains("Counter.OnInitialized", f.Shell.Debugger.Frames[0].Name, StringComparison.Ordinal);
        Assert.Same(watch, f.Shell.HotReloadProgram); // the same dotnet watch

        await StopAndCheckAsync(f, restarted);
    }
}
