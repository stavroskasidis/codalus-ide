using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text;
using Codalus.Platform;

namespace Codalus.Debugging.Tests;

/// <summary>
/// M54 (ADR 0086), on every OS: CoreCLR's debugger adapter of our own (<c>codalus-debughost --clr-dap</c>) against the
/// real runtime through dbgshim, and the launcher it starts programs with (<c>--launch</c>). A launch stops on
/// <c>Main</c>'s first line, binds breakpoints as modules load, reads locals and members, evaluates through func-eval,
/// steps, and ends with the program's own exit code (on macOS too, which netcoredbg reports as 0); the launch's
/// arguments, environment and working directory reach the program; an attach binds its breakpoints on the attach's
/// module loads. The launcher ends a program when the adapter goes away, before or after it ran, unless told to detach.
/// </summary>
public sealed class ClrDebuggerTests(DebuggeeFixture fixture) : IClassFixture<DebuggeeFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly DapJsonContext s_json = DapJsonContext.Default;

    private static string Host => Path.Combine(AppContext.BaseDirectory, "codalus-debughost.dll");

    private static DebugAdapterStartInfo Adapter() => new(DebuggeeFixture.DotnetHost, [Host, CoreClrAdapter.AdapterArgument], AppContext.BaseDirectory);

    private int Line(string marker) => DebuggeeFixture.Line(fixture.Program, marker);

    [Fact]
    public async Task A_func_eval_that_threw_isnt_stopped_for_class_constructors_while_it_unwinds()
    {
        // 300 ms into a func-eval the debugger stops the program to let threads that run a class constructor run. One that
        // threw is unwinding, not waiting for one: the stop then left it stopped on Windows, waiting in coreclr's
        // WaitForDebugSuspendHelper until the abort (DataTipDebuggerTests' throwing getter on a busy runner, the 1.1.0
        // release run 46230935202). Here the unwinding takes 600 ms (a finally that sleeps), so the check always comes in it.
        var logs = Directory.CreateTempSubdirectory("codalus-clr-dap-").FullName;
        try
        {
            await using (var adapter = await DebugAdapter.StartAsync(Adapter() with { Environment = new Dictionary<string, string> { ["CODALUS_CLR_DEBUGGER_LOG"] = logs } }, Ct))
            {
                var events = new EventLog(adapter);
                await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll], fixture.Folder, Type: "coreclr"), s_json.NetFxDebugArguments, Ct);
                await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
                await adapter.SetBreakpointsAsync(fixture.Program, [new SourceBreakpoint(Line("first"))], Ct);
                await adapter.ConfigurationDoneAsync(Ct);
                var stop = await events.StoppedAsync();
                var top = (await adapter.StackTraceAsync(stop.ThreadId!.Value, 1, Ct)).StackFrames[0];

                var clock = Stopwatch.StartNew();
                var error = await Record.ExceptionAsync(() => adapter.EvaluateAsync("Debuggee.EvalProbes.ThrowsThroughASlowFinally()", top.Id, "watch", Ct));
                Assert.True(error is DapException { Message: var message } && message.Contains("Thrown through a slow finally.", StringComparison.Ordinal), $"The evaluation, after {clock.ElapsedMilliseconds} ms: {error?.GetType().Name}: {error?.Message}");
                await adapter.DisconnectAsync(terminateDebuggee: true, Ct);
            }

            var log = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(logs, "clr-dap-*.log")), Ct);
            Assert.DoesNotContain("didn't return in", log, StringComparison.Ordinal);
            Assert.False(log.Contains("runs a class constructor", StringComparison.Ordinal), "The adapter's log:\n" + log);
        }
        finally
        {
            Directory.Delete(logs, recursive: true);
        }
    }

    [Fact]
    public async Task A_func_eval_that_times_out_logs_every_threads_stack_before_its_abort()
    {
        // The diagnostic for DataTipDebuggerTests' throwing getter, which stalls on Windows after its catch handler is
        // found (docs/ci-flakes.md, runs 41084559512 and 41251924698): what the eval thread waits on, and where the others are.
        var logs = Directory.CreateTempSubdirectory("codalus-clr-dap-").FullName;
        try
        {
            await using (var adapter = await DebugAdapter.StartAsync(Adapter() with { Environment = new Dictionary<string, string> { ["CODALUS_CLR_DEBUGGER_LOG"] = logs } }, Ct))
            {
                var events = new EventLog(adapter);
                await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll], fixture.Folder, Type: "coreclr"), s_json.NetFxDebugArguments, Ct);
                await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
                await adapter.SetBreakpointsAsync(fixture.Program, [new SourceBreakpoint(Line("first"))], Ct);
                await adapter.ConfigurationDoneAsync(Ct);
                var stop = await events.StoppedAsync();
                var top = (await adapter.StackTraceAsync(stop.ThreadId!.Value, 1, Ct)).StackFrames[0];

                // Sleep(-1) never returns: the eval times out after 5 s, and the session aborts it. (On Linux the managed wait
                // doesn't take the abort: the eval runs on, and the program with it; TODO(issue) at CorDebugTarget.TryAbort.)
                var error = await Assert.ThrowsAsync<DapException>(() => adapter.EvaluateAsync("System.Threading.Thread.Sleep(-1)", top.Id, "watch", Ct));
                Assert.Contains("timed out", error.Message, StringComparison.Ordinal);
                await adapter.DisconnectAsync(terminateDebuggee: true, Ct);
            }

            var log = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(logs, "clr-dap-*.log")), Ct);
            const string Header = "The threads before the abort, innermost frame first:";
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(log, @"A func-eval on thread \d+ didn't return in 5 s \([^)]*abort") && log.Contains(Header, StringComparison.Ordinal), "The adapter's log:\n" + log);
            var threads = log[(log.IndexOf(Header, StringComparison.Ordinal) + Header.Length)..];

            // The eval thread: Sleep above the evaluation's frame, Main (where the program stopped) below it.
            var evalThread = threads.Split("\n  thread ").First(t => t.Contains("[Function Evaluation]", StringComparison.Ordinal));

            // Each thread by its id and name (an unnamed one by its id), which tells the native-only ones apart.
            Assert.Matches(@"^\d+ \((Thread \d+|[^)]+)\):", evalThread.TrimStart(' ', '\r', '\n').Replace("thread ", "", StringComparison.Ordinal));
            var evaluation = evalThread.IndexOf("[Function Evaluation]", StringComparison.Ordinal);
            Assert.Contains("Sleep", evalThread[..evaluation], StringComparison.Ordinal);
            Assert.Contains("Program", evalThread[evaluation..], StringComparison.Ordinal);

            // Where a native frame's code is, as a module and an offset: what a wait in native code waits in (the runtime,
            // the OS loader), which "[Native Code]" alone didn't say (Windows CI, run 43731649744, docs/ci-flakes.md).
            Assert.True(System.Text.RegularExpressions.Regex.IsMatch(threads, @"\[Native Code\] at [^\s+]+\+0x[0-9A-F]+"), "The threads:\n" + threads);

            // A dump of the program beside the log, written by its runtime while it was stopped: the native stacks and the
            // memory, which tell what an eval waiting in native code waits on (Windows CI, runs 41449676058 and
            // 43731649744; Linux CI, run 43587457886).
            var dump = Assert.Single(Directory.GetFiles(logs, "func-eval-*.dmp"));
            Assert.True(new FileInfo(dump).Length > 0, "An empty dump.");
            Assert.Contains("A dump of the program: " + dump, log, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(logs, recursive: true);
        }
    }

    /// <summary>
    /// In a container or on another machine the program's sources are the client's, not where the debugger runs: its
    /// frames still name their document and line, which the client maps. Asked of the debugger's own disk, every frame
    /// in a rootless podman container had none, and the editor never showed the stop (ContainerShellTests under WSL,
    /// docs/ci-flakes.md). Locally a document that isn't on disk stays out, as before.
    /// </summary>
    [Fact]
    public async Task Frames_name_their_document_and_line_when_the_sources_are_the_clients_though_not_on_the_debuggers_disk()
    {
        var line = Line("loop");
        var away = fixture.Program + ".away";
        File.Move(fixture.Program, away);
        try
        {
            foreach (var sourcesOnClient in new[] { true, false })
            {
                await using var adapter = await DebugAdapter.StartAsync(Adapter(), Ct);
                var events = new EventLog(adapter);
                await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll], fixture.Folder, Type: "coreclr") { SourcesOnClient = sourcesOnClient }, s_json.NetFxDebugArguments, Ct);
                await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
                await adapter.SetBreakpointsAsync(fixture.Program, [new SourceBreakpoint(line)], Ct);
                await adapter.ConfigurationDoneAsync(Ct);
                var stop = await events.StoppedAsync();
                var top = (await adapter.StackTraceAsync(stop.ThreadId!.Value, 1, Ct)).StackFrames[0];
                if (sourcesOnClient)
                {
                    Assert.Equal((Path.GetFileName(fixture.Program), line), (Path.GetFileName(top.Source?.Path), top.Line));
                    Assert.Equal(fixture.Program, top.Source!.Path, ignoreCase: OperatingSystem.IsWindows());
                }
                else
                {
                    Assert.Equal((null, 0), (top.Source?.Path, top.Line));
                }

                await adapter.DisconnectAsync(terminateDebuggee: true, Ct);
            }
        }
        finally
        {
            File.Move(away, fixture.Program);
        }
    }

    [Fact]
    public async Task A_launch_stops_on_the_first_line_and_at_breakpoints_evaluates_steps_and_ends_with_its_exit_code()
    {
        await using var adapter = await DebugAdapter.StartAsync(Adapter(), Ct);
        var events = new EventLog(adapter);
        await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll], fixture.Folder, Type: "coreclr"), s_json.NetFxDebugArguments, Ct);
        await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
        await adapter.SetBreakpointsAsync(fixture.Program, [new SourceBreakpoint(Line("first")), new SourceBreakpoint(Line("loop"))], Ct);
        await adapter.SetBreakpointsAsync(fixture.Types, [new SourceBreakpoint(DebuggeeFixture.Line(fixture.Types, "describe"))], Ct);
        await adapter.ConfigurationDoneAsync(Ct);

        // Main's first line: the program ran no code of its own before the debugger was there.
        var first = await events.StoppedAsync();
        Assert.Equal("breakpoint", first.Reason);
        var thread = first.ThreadId!.Value;
        Assert.Equal(Line("first"), (await adapter.StackTraceAsync(thread, 1, Ct)).StackFrames[0].Line);

        // The loop: locals, evaluation (an indexer through func-eval, operators), and a step over.
        await adapter.ContinueAsync(thread, Ct);
        var loop = await events.StoppedAsync();
        var top = (await adapter.StackTraceAsync(loop.ThreadId!.Value, 1, Ct)).StackFrames[0];
        Assert.Equal(Line("loop"), top.Line);
        var locals = await adapter.VariablesAsync(Assert.Single(await adapter.ScopesAsync(top.Id, Ct)).VariablesReference, Ct);
        Assert.Equal("0", locals.Single(v => v.Name == "total").Value);
        Assert.Equal("0", locals.Single(v => v.Name == "i").Value);
        Assert.Equal("5", (await adapter.EvaluateAsync("numbers.Count", top.Id, "watch", Ct)).Result);
        Assert.Equal("3", (await adapter.EvaluateAsync("numbers[2] + total", top.Id, "watch", Ct)).Result);

        // A method of a number in the frame: its func-eval threw "Enum value was out of legal range" for every one.
        Assert.Equal("\"0\"", (await adapter.EvaluateAsync("total.ToString(System.Globalization.CultureInfo.InvariantCulture)", top.Id, "watch", Ct)).Result);
        Assert.Equal("-1", (await adapter.EvaluateAsync("total.CompareTo(1)", top.Id, "watch", Ct)).Result);
        await adapter.NextAsync(loop.ThreadId.Value, Ct);
        Assert.Equal("step", (await events.StoppedAsync()).Reason);

        // In Describe: a record's members, and its getter through func-eval.
        await adapter.SetBreakpointsAsync(fixture.Program, [], Ct);
        await adapter.ContinueAsync(loop.ThreadId.Value, Ct);
        var describe = await events.StoppedAsync();
        var frame = (await adapter.StackTraceAsync(describe.ThreadId!.Value, 1, Ct)).StackFrames[0];
        Assert.Equal("Debuggee.Describer.Describe", frame.Name);
        Assert.Equal("\"Ada\"", (await adapter.EvaluateAsync("person.Name", frame.Id, "watch", Ct)).Result);
        Assert.Equal("37", (await adapter.EvaluateAsync("person.Age + 1", frame.Id, "watch", Ct)).Result);
        Assert.Equal("\"ADA\"", (await adapter.EvaluateAsync("person.Name.ToUpper()", frame.Id, "watch", Ct)).Result);

        // And the end: the program's own exit code (its total) and its output, on every OS.
        await adapter.SetBreakpointsAsync(fixture.Types, [], Ct);
        await adapter.ContinueAsync(describe.ThreadId.Value, Ct);
        var exited = await events.NextAsync(DapEvents.Exited);

        // A client that asks for the threads once the program has exited gets none: the runtime's process is gone, and
        // asking it crashed the adapter on macOS (a SIGSEGV in CordbProcess::EnumerateThreads, macOS CI, run
        // 43755266667). The adapter ends on its own 200 ms after the program, so on a loaded runner the request can
        // find it gone (Windows CI, run 43795741043): then it must have ended cleanly, not crashed.
        try
        {
            Assert.Empty(await adapter.ThreadsAsync(Ct));
            Assert.Empty(await adapter.ThreadsAsync(Ct));
        }
        catch (DapConnectionLostException)
        {
            Assert.Equal(0, await adapter.AdapterExited.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        }

        Assert.Equal(15, exited.Body.GetProperty("exitCode").GetInt32());
        await events.NextAsync(DapEvents.Terminated);
        Assert.Contains("total=15 Ada is 36", events.Output, StringComparison.Ordinal);
        Assert.Contains("done", events.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The session ends when the program does, though the runtime's <c>ExitProcess</c> never reaches the adapter: on
    /// Linux CI (the nightly, run 44879237998) a program wrote its last line and returned from Main, no ExitProcess came,
    /// and the session never said "exited". The launcher's word ends it, with the program's exit code and its output.
    /// </summary>
    [Fact]
    public async Task The_session_ends_with_the_program_though_the_runtimes_exit_callback_never_comes()
    {
        var logs = Directory.CreateTempSubdirectory("codalus-clr-dap-").FullName;
        try
        {
            var environment = new Dictionary<string, string> { ["CODALUS_CLR_DEBUGGER_LOG"] = logs, ["CODALUS_CLR_DEBUGGER_DROP_EXIT_PROCESS"] = "1" };
            await using (var adapter = await DebugAdapter.StartAsync(Adapter() with { Environment = environment }, Ct))
            {
                var events = new EventLog(adapter);
                await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll], fixture.Folder, Type: "coreclr"), s_json.NetFxDebugArguments, Ct);
                await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
                await adapter.ConfigurationDoneAsync(Ct);

                var exited = await events.NextAsync(DapEvents.Exited);
                Assert.Equal(15, exited.Body.GetProperty("exitCode").GetInt32());
                await events.NextAsync(DapEvents.Terminated);
                Assert.Contains("done", events.Output, StringComparison.Ordinal);
            }

            // The log says the callback came and was dropped, and that the launcher's word ended the session.
            var log = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(logs, "clr-dap-*.log")), Ct);
            Assert.True(log.Contains("[clr] ExitProcess (dropped", StringComparison.Ordinal)
                && log.Contains("[clr] the launcher says the program ended with exit code 15", StringComparison.Ordinal)
                && log.Contains("the session ends without it", StringComparison.Ordinal), "The adapter's log:\n" + log);
        }
        finally
        {
            Directory.Delete(logs, recursive: true);
        }
    }

    /// <summary>
    /// A module that loads, a thread that starts or ends, and a log message are continued from the runtime's callback
    /// thread once the session has handled them, not by the session from its own thread: a continue from there as the
    /// program ended crashed mscordbi's transport thread on macOS (CI runs 43344309044 and 45578318597; the adapter's
    /// log ended with "continue (the session's)" after a module that loaded during the exit). A program run to its end
    /// with no breakpoint has no stop: the session continues only its exceptions (it may evaluate on those, which needs
    /// the callback thread), and every other continue in the log is the callback's.
    /// </summary>
    [Fact]
    public async Task Modules_and_threads_are_continued_from_the_runtimes_callback_thread_not_the_sessions()
    {
        var logs = Directory.CreateTempSubdirectory("codalus-clr-dap-").FullName;
        try
        {
            await using (var adapter = await DebugAdapter.StartAsync(Adapter() with { Environment = new Dictionary<string, string> { ["CODALUS_CLR_DEBUGGER_LOG"] = logs } }, Ct))
            {
                var events = new EventLog(adapter);
                await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll], fixture.Folder, Type: "coreclr"), s_json.NetFxDebugArguments, Ct);
                await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
                await adapter.ConfigurationDoneAsync(Ct);

                Assert.Equal(15, (await events.NextAsync(DapEvents.Exited)).Body.GetProperty("exitCode").GetInt32());
                await events.NextAsync(DapEvents.Terminated);
            }

            var log = await File.ReadAllTextAsync(Assert.Single(Directory.GetFiles(logs, "clr-dap-*.log")), Ct);
            Assert.True(log.Contains("[clr] continue after LoadModule", StringComparison.Ordinal)
                && log.Contains("[clr] continue after CreateThread", StringComparison.Ordinal)
                && !log.Contains("the session didn't handle", StringComparison.Ordinal), "The adapter's log:\n" + log);

            // Each of the session's continues follows an exception handed to it (the program throws and catches one: its
            // first-chance and user first-chance stages), never a module, a thread or a log message. The line before is
            // the stage's own: a thread can end between the two stages (Linux CI, run 46055339275), and its continue
            // came between the first stage's line and the second's continue when only the callback's continues were said.
            string? before = null;
            foreach (var line in log.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("[clr] ", StringComparison.Ordinal)))
            {
                if (line == "[clr] continue (the session's)")
                {
                    Assert.True(before?.StartsWith("[clr] to the session: Exception", StringComparison.Ordinal) == true, $"A continue of the session's after '{before}'. The adapter's log:\n{log}");
                }
                else
                {
                    before = line;
                }
            }
        }
        finally
        {
            Directory.Delete(logs, recursive: true);
        }
    }

    [Fact]
    public async Task The_launch_gives_the_program_its_arguments_environment_and_working_directory()
    {
        // The file the program waits for, by a path with spaces: it goes on only if the argument came through whole.
        var folder = Directory.CreateDirectory(Path.Combine(fixture.Folder, "a folder with spaces")).FullName;
        var wait = Path.Combine(folder, "go on.txt");
        File.WriteAllText(wait, string.Empty);
        await using var adapter = await DebugAdapter.StartAsync(Adapter(), Ct);
        var events = new EventLog(adapter);
        var env = new Dictionary<string, string> { ["CODALUS_CLR_TEST"] = "from the launch ü" };
        await adapter.LaunchAsync(new NetFxDebugArguments(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll, "--wait-for", wait], folder, env, Type: "coreclr"), s_json.NetFxDebugArguments, Ct);
        await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
        await adapter.SetBreakpointsAsync(fixture.Program, [new SourceBreakpoint(Line("loop"))], Ct);
        await adapter.ConfigurationDoneAsync(Ct);

        var stopped = await events.StoppedAsync();
        var top = (await adapter.StackTraceAsync(stopped.ThreadId!.Value, 1, Ct)).StackFrames[0];
        Assert.Equal(Line("loop"), top.Line);
        Assert.Equal("\"from the launch ü\"", (await adapter.EvaluateAsync("Environment.GetEnvironmentVariable(\"CODALUS_CLR_TEST\")", top.Id, "watch", Ct)).Result);
        Assert.Equal(Quoted(folder), (await adapter.EvaluateAsync("Environment.CurrentDirectory", top.Id, "watch", Ct)).Result);
        await events.OutputContainsAsync("waiting");

        await adapter.SetBreakpointsAsync(fixture.Program, [], Ct);
        await adapter.ContinueAsync(stopped.ThreadId.Value, Ct);
        Assert.Equal(15, (await events.NextAsync(DapEvents.Exited)).Body.GetProperty("exitCode").GetInt32());
    }

    [Fact]
    public async Task An_attach_binds_breakpoints_as_the_modules_are_reported_and_stops_there()
    {
        var go = Path.Combine(fixture.Folder, "attach-" + Guid.NewGuid().ToString("N"));
        using var program = Process.Start(new ProcessStartInfo(DebuggeeFixture.DotnetHost, ["exec", fixture.Dll, "--wait-for", go])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            WorkingDirectory = fixture.Folder,
        })!;
        try
        {
            Assert.Equal("waiting", await program.StandardOutput.ReadLineAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60), Ct));
            await using var adapter = await DebugAdapter.StartAsync(Adapter(), Ct);
            var events = new EventLog(adapter);
            await adapter.AttachAsync(new NetFxDebugArguments(ProcessId: program.Id, Type: "coreclr", Request: "attach"), s_json.NetFxDebugArguments, Ct);
            await adapter.Initialized.WaitAsync(TimeSpan.FromSeconds(60), Ct);
            var set = await adapter.SetBreakpointsAsync(fixture.Program, [new SourceBreakpoint(Line("loop"))], Ct);
            await adapter.ConfigurationDoneAsync(Ct);

            // The breakpoint is bound once the attach has reported the program's module, before it goes on.
            await WaitUntilAsync(() => events.All.Any(e => e.Name == DapEvents.Breakpoint && e.Body.GetProperty("breakpoint").GetProperty("verified").GetBoolean()) || set[0].Verified, "the breakpoint to bind");
            File.WriteAllText(go, string.Empty);
            var stopped = await events.StoppedAsync();
            var top = (await adapter.StackTraceAsync(stopped.ThreadId!.Value, 1, Ct)).StackFrames[0];
            Assert.Equal(Line("loop"), top.Line);
            Assert.Equal("0", (await adapter.EvaluateAsync("total", top.Id, "watch", Ct)).Result);

            await adapter.DisconnectAsync(terminateDebuggee: false, Ct);
            await program.WaitForExitAsync(Ct).WaitAsync(TimeSpan.FromSeconds(60), Ct);
            Assert.Equal(15, program.ExitCode);
        }
        finally
        {
            if (!program.HasExited)
            {
                ProcessTree.Kill(program);
            }
        }
    }

    [Fact]
    public async Task The_launcher_reports_the_exit_code_of_the_program_it_resumed()
    {
        await using var launcher = await LauncherSession.StartAsync(fixture.Dll, [], fixture.Folder);
        await launcher.SendAsync("resume");
        Assert.Equal("exit 15", await launcher.ReadAsync());
        Assert.Equal(15, await launcher.ExitCodeAsync());
        Assert.Contains("total=15", launcher.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_launcher_kills_a_program_never_resumed_when_the_debugger_goes_away()
    {
        await using var launcher = await LauncherSession.StartAsync(fixture.Dll, [], fixture.Folder);
        using var program = Process.GetProcessById(launcher.ProgramId);
        launcher.ClosePipe();
        var code = await launcher.ExitCodeAsync();
        Assert.True(code == 1, $"exit code {code}: {launcher.Output}");
        await WaitUntilAsync(() => HasEnded(program), "the program to end");
        Assert.DoesNotContain("total=", launcher.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_launcher_ends_a_running_program_when_the_debugger_goes_away_unless_it_detached()
    {
        // Gone away: the waiting program is ended.
        var never = Path.Combine(fixture.Folder, "never-" + Guid.NewGuid().ToString("N"));
        await using (var launcher = await LauncherSession.StartAsync(fixture.Dll, ["--wait-for", never], fixture.Folder))
        {
            using var program = Process.GetProcessById(launcher.ProgramId);
            await launcher.SendAsync("resume");
            await WaitUntilAsync(() => launcher.Output.Contains("waiting", StringComparison.Ordinal), "the program to start");
            launcher.ClosePipe();
            var code = await launcher.ExitCodeAsync();
            Assert.True(code is not 0 and not -532462766, $"exit code {code}: {launcher.Output}");
            await WaitUntilAsync(() => HasEnded(program), "the program to end");
        }

        // Detached: it goes on, and its exit code is still the launcher's.
        var go = Path.Combine(fixture.Folder, "go-" + Guid.NewGuid().ToString("N"));
        await using (var launcher = await LauncherSession.StartAsync(fixture.Dll, ["--wait-for", go], fixture.Folder))
        {
            await launcher.SendAsync("resume");
            await WaitUntilAsync(() => launcher.Output.Contains("waiting", StringComparison.Ordinal), "the program to start");
            await launcher.SendAsync("detach");
            launcher.ClosePipe();
            await Task.Delay(500, Ct);
            Assert.False(HasEnded(Process.GetProcessById(launcher.ProgramId)));
            File.WriteAllText(go, string.Empty);
            var code = await launcher.ExitCodeAsync();
            Assert.True(code == 15, $"exit code {code}: {launcher.Output}");
        }
    }

    private static string Quoted(string text) => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal) + "\"";

    private static bool HasEnded(Process process)
    {
        try
        {
            process.Refresh();
            return process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"Timed out waiting for {what}.");
            await Task.Delay(50, Ct);
        }
    }

    /// <summary>The launcher on its own, with this test as the adapter on the other end of its pipe.</summary>
    private sealed class LauncherSession : IAsyncDisposable
    {
        private readonly NamedPipeServerStream _pipe;
        private readonly StreamReader _reader;
        private readonly StreamWriter _writer;
        private readonly Process _launcher;
        private readonly StringBuilder _output = new();
        private bool _closed;

        private LauncherSession(NamedPipeServerStream pipe, Process launcher)
        {
            _pipe = pipe;
            _launcher = launcher;
            _reader = new StreamReader(pipe, Encoding.UTF8, false, leaveOpen: true);
            _writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true, NewLine = "\n" };
        }

        public int ProgramId { get; private set; }

        public string Output
        {
            get
            {
                lock (_output)
                {
                    return _output.ToString();
                }
            }
        }

        public static async Task<LauncherSession> StartAsync(string dll, string[] arguments, string folder)
        {
            var name = "codalus-test-" + Guid.NewGuid().ToString("N")[..8];
            var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var launcher = Process.Start(new ProcessStartInfo(DebuggeeFixture.DotnetHost, [Host, CoreClrAdapter.LaunchArgument, name, DebuggeeFixture.DotnetHost, "exec", dll, .. arguments])
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = folder,
            })!;
            // Connected first: setting AutoFlush flushes, which an unconnected pipe refuses.
            await pipe.WaitForConnectionAsync(Ct).WaitAsync(TimeSpan.FromSeconds(60), Ct);
            var session = new LauncherSession(pipe, launcher);
            launcher.OutputDataReceived += (_, e) => session.Append(e.Data);
            launcher.ErrorDataReceived += (_, e) => session.Append(e.Data);
            launcher.BeginOutputReadLine();
            launcher.BeginErrorReadLine();
            var report = await session.ReadAsync();
            Assert.StartsWith("pid ", report, StringComparison.Ordinal);
            session.ProgramId = int.Parse(report.AsSpan(4), CultureInfo.InvariantCulture);
            return session;
        }

        public Task SendAsync(string message) => _writer.WriteLineAsync(message);

        public async Task<string> ReadAsync() =>
            await _reader.ReadLineAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(60), Ct) ?? throw new EndOfStreamException("The launcher closed its pipe.");

        public void ClosePipe()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            try
            {
                _writer.Dispose();
            }
            catch (IOException)
            {
                // The launcher went away first.
            }

            _reader.Dispose();
            _pipe.Dispose();
        }

        public async Task<int> ExitCodeAsync()
        {
            await _launcher.WaitForExitAsync(Ct).WaitAsync(TimeSpan.FromSeconds(60), Ct);
            return _launcher.ExitCode;
        }

        public async ValueTask DisposeAsync()
        {
            ClosePipe();
            if (!_launcher.HasExited)
            {
                ProcessTree.Kill(_launcher);
            }

            await _launcher.WaitForExitAsync(CancellationToken.None);
            _launcher.Dispose();
        }

        private void Append(string? line)
        {
            if (line is not null)
            {
                lock (_output)
                {
                    _output.AppendLine(line);
                }
            }
        }
    }
}
