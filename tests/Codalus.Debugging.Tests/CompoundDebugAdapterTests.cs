using System.Text.Json;

namespace Codalus.Debugging.Tests;

/// <summary>
/// M16d (ADR 0027): a compound session (a server and its page) through <see cref="CompoundDebugAdapter"/>, on fake
/// adapters: ids route requests, breakpoints merge, stops wait their turn, and one adapter's end ends the session.
/// </summary>
public sealed class CompoundDebugAdapterTests
{
    /// <summary>A part's thread 1 in the session: its own id times the parts, plus its index.</summary>
    private const int M = CompoundDebugAdapter.MaxParts;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(CompoundDebugAdapter Compound, FakeAdapter Server, FakeAdapter Browser, List<DapEvent> Events)> CreateAsync()
    {
        var server = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var browser = new FakeAdapter([new DapThread(1, "localhost:5000/counter")]);
        var compound = new CompoundDebugAdapter(server, "Server");
        var events = new List<DapEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };
        await compound.AddAsync(browser, "Browser", _ => Task.CompletedTask, Ct);
        return (compound, server, browser, events);
    }

    private static T[] Events<T>(List<DapEvent> events, string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        lock (events)
        {
            return [.. events.Where(e => e.Name == name).Select(e => e.Body.Deserialize(type)!)];
        }
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out.");
            await Task.Delay(10, Ct);
        }
    }

    [Fact]
    public async Task Ids_send_each_request_to_the_adapter_it_came_from()
    {
        var (compound, server, browser, _) = await CreateAsync();
        var threads = await compound.ThreadsAsync(Ct);
        Assert.Equal([new DapThread(M, "Main Thread"), new DapThread(M + 1, "Browser: localhost:5000/counter")], threads);

        var frames = (await compound.StackTraceAsync(M + 1, 20, Ct)).StackFrames;
        Assert.Equal(1, browser.Requests.Count(r => r == "stackTrace 1"));
        Assert.Equal(7 * CompoundDebugAdapter.MaxParts + 1, frames[0].Id);

        var scopes = await compound.ScopesAsync(frames[0].Id, Ct);
        Assert.Contains("scopes 7", browser.Requests);
        Assert.Equal(9 * CompoundDebugAdapter.MaxParts + 1, scopes[0].VariablesReference);
        var variables = await compound.VariablesAsync(scopes[0].VariablesReference, Ct);
        Assert.Contains("variables 9", browser.Requests);
        Assert.Equal(0, variables[0].VariablesReference); // none stays none

        await compound.StackTraceAsync(M, 20, Ct);
        Assert.Contains("stackTrace 1", server.Requests);
        Assert.Equal(await compound.EvaluateAsync("x", 7 * CompoundDebugAdapter.MaxParts, "watch", Ct), new EvaluateResponse("x", VariablesReference: 0));
        Assert.Contains("evaluate x 7", server.Requests);
    }

    [Fact]
    public async Task A_breakpoint_is_bound_when_either_adapter_binds_it_and_joining_adapters_get_it()
    {
        var server = new FakeAdapter([]) { Binds = false };
        var compound = new CompoundDebugAdapter(server, "Server");
        var events = new List<DapEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };

        var result = await compound.SetBreakpointsAsync("/app/Counter.razor", [new SourceBreakpoint(12)], Ct);
        Assert.False(result[0].Verified);
        var id = result[0].Id!.Value;

        // The browser joins, gets the breakpoint and binds it: the session's breakpoint is bound.
        var browser = new FakeAdapter([]);
        await compound.AddAsync(browser, "Browser", _ => Task.CompletedTask, Ct);
        Assert.Contains("setBreakpoints /app/Counter.razor 12", browser.Requests);
        var changed = Events(events, DapEvents.Breakpoint, DapJsonContext.Default.BreakpointEvent).Last();
        Assert.Equal(id, changed.Breakpoint.Id);
        Assert.True(changed.Breakpoint.Verified);

        // An adapter's later event about its own id is reported under the session's id.
        await server.RaiseAsync(DapEvents.Breakpoint, new BreakpointEvent("changed", new Breakpoint(server.LastBreakpointIds[0], Verified: true)), DapJsonContext.Default.BreakpointEvent);
        Assert.Equal(id, Events(events, DapEvents.Breakpoint, DapJsonContext.Default.BreakpointEvent).Last().Breakpoint.Id);

        // Both get the next change of the file.
        var again = await compound.SetBreakpointsAsync("/app/Counter.razor", [new SourceBreakpoint(12), new SourceBreakpoint(20)], Ct);
        Assert.Equal(2, again.Length);
        Assert.All(again, b => Assert.True(b.Verified));
        Assert.Contains("setBreakpoints /app/Counter.razor 12,20", server.Requests);
        Assert.Contains("setBreakpoints /app/Counter.razor 12,20", browser.Requests);
    }

    [Fact]
    public async Task A_file_excluded_from_the_server_keeps_its_breakpoints_in_the_page_with_the_reason_elsewhere()
    {
        // #75: dotnet watch reported the file updated; the server runs the code it started with, so its lines no
        // longer match: its breakpoints leave the server and stay in the page.
        var (compound, server, browser, _) = await CreateAsync();
        await compound.SetBreakpointsAsync("/app/Counter.razor", [new SourceBreakpoint(12)], Ct);
        compound.ExcludeFromPart(0, "/app/Counter.razor", "The server runs the code it started with until a restart.");
        Assert.Equal(["/app/Counter.razor"], compound.ExcludedFrom(0));

        var bound = await compound.SetBreakpointsAsync("/app/Counter.razor", [new SourceBreakpoint(12)], Ct);
        Assert.Equal("setBreakpoints /app/Counter.razor ", server.Requests.Last(r => r.StartsWith("setBreakpoints", StringComparison.Ordinal)));
        Assert.Equal("setBreakpoints /app/Counter.razor 12", browser.Requests.Last(r => r.StartsWith("setBreakpoints", StringComparison.Ordinal)));
        Assert.True(bound[0].Verified); // the page binds it

        // A file only the server could bind shows why it doesn't.
        var serverOnly = new CompoundDebugAdapter(new FakeAdapter([]), "Server");
        await serverOnly.AddAsync(new FakeAdapter([]) { Binds = false }, "Browser", _ => Task.CompletedTask, Ct);
        serverOnly.ExcludeFromPart(0, "/APP/program.cs", "The server runs the code it started with until a restart.");
        var unbound = await serverOnly.SetBreakpointsAsync("/app/Program.cs", [new SourceBreakpoint(3)], Ct);
        Assert.False(unbound[0].Verified);
        Assert.Equal("The server runs the code it started with until a restart.", unbound[0].Message);

        // Cleared (a new server after a restart), the server gets the file again.
        compound.ClearExclusions(0);
        Assert.Empty(compound.ExcludedFrom(0));
        await compound.SetBreakpointsAsync("/app/Counter.razor", [new SourceBreakpoint(12)], Ct);
        Assert.Equal("setBreakpoints /app/Counter.razor 12", server.Requests.Last(r => r.StartsWith("setBreakpoints", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Detaching_the_primary_leaves_its_program_running_and_closes_the_page()
    {
        // #75: before dotnet watch restarts the server, the debugger leaves it; the page's browser closes.
        var (compound, server, browser, events) = await CreateAsync();
        await compound.DetachPrimaryAsync(Ct);
        Assert.Contains("disconnect True", browser.Requests);
        Assert.Contains("disconnect False", server.Requests);
        Assert.DoesNotContain("disconnect True", server.Requests);
        // The page's end doesn't reach the server (no terminate after the fact): the session closes with the primary.
        await compound.Closed.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await Task.Delay(100, Ct);
        Assert.Equal(1, server.Requests.Count(r => r.StartsWith("disconnect", StringComparison.Ordinal)));
        _ = events;
    }

    [Fact]
    public async Task Detaching_the_primary_ends_its_adapter_before_the_page_closes()
    {
        // netcoredbg holds the server's PDBs until it ends; dotnet watch's rebuild on Windows can't replace them, so a
        // slow browser end must not keep it (Windows CI, run 40863024322).
        var page = new TaskCompletionSource();
        var server = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var browser = new FakeAdapter([new DapThread(1, "localhost:5000/counter")]) { DisconnectGate = page.Task };
        var compound = new CompoundDebugAdapter(server, "Server");
        await compound.AddAsync(browser, "Browser", _ => Task.CompletedTask, Ct);

        var detach = compound.DetachPrimaryAsync(Ct);
        await WaitAsync(() => browser.Requests.Contains("disconnect True"));
        Assert.Contains("disconnect False", server.Requests);
        Assert.True(server.Disposed);
        Assert.False(compound.Closed.IsCompleted); // the session ends once the page closed

        page.SetResult();
        await detach.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await compound.Closed.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await compound.DisposeAsync();
        Assert.True(browser.Disposed);
    }

    [Fact]
    public async Task A_detach_after_the_server_ended_the_session_leaves_it_alone()
    {
        // The server exited while the detach was prepared (macOS CI, run 40873591881): its end ended the session, and
        // the late detach must not disconnect or dispose the primary a second time.
        var (compound, server, browser, _) = await CreateAsync();
        await server.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        await compound.Closed.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        var browserRequests = browser.Requests.Count;

        await compound.DetachPrimaryAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.DoesNotContain(server.Requests, r => r.StartsWith("disconnect", StringComparison.Ordinal));
        Assert.False(server.Disposed);
        Assert.Equal(browserRequests, browser.Requests.Count);
    }

    [Fact]
    public async Task A_stop_waits_while_another_one_shows_and_shows_when_it_resumes()
    {
        var (compound, server, browser, events) = await CreateAsync();
        await server.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await browser.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Equal([M], Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Select(s => s.ThreadId));

        await compound.ContinueAsync(M, Ct);
        Assert.Contains("continue 1", server.Requests);
        Assert.DoesNotContain("continue 1", browser.Requests);
        await WaitAsync(() => Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Length == 2);
        Assert.Equal([M, M + 1], Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Select(s => s.ThreadId));
    }

    [Fact]
    public async Task Break_all_pauses_every_adapter_and_continue_resumes_every_paused_one()
    {
        var (compound, server, browser, events) = await CreateAsync();
        await compound.PauseAsync(0, Ct);
        Assert.Contains("pause 0", server.Requests);
        Assert.Contains("pause 0", browser.Requests);
        await server.RaiseAsync(DapEvents.Stopped, new StoppedEvent("pause", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await browser.RaiseAsync(DapEvents.Stopped, new StoppedEvent("pause", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Single(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent));

        await compound.ContinueAsync(M, Ct);
        Assert.Contains("continue 1", server.Requests);
        Assert.Contains("continue 1", browser.Requests);
        await Task.Delay(100, Ct);
        Assert.Single(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent)); // nothing left to show
    }

    [Fact]
    public async Task When_one_adapter_ends_the_others_are_ended_and_the_session_ends_once()
    {
        var (compound, server, browser, events) = await CreateAsync();
        await browser.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.Contains("disconnect True", server.Requests);
        await server.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.Single(events, e => e.Name == DapEvents.Terminated);
        Assert.True(compound.Closed.IsCompleted);
    }

    [Fact]
    public async Task An_adapter_that_cannot_join_leaves_the_session_running()
    {
        var server = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(server, "Server");
        var browser = new FakeAdapter([new DapThread(1, "page")]);
        await Assert.ThrowsAsync<DapException>(() => compound.AddAsync(browser, "Browser", _ => throw new DapException("launch", "no browser"), Ct));
        Assert.Equal(1, compound.PartCount);
        Assert.Equal([new DapThread(M, "Main Thread")], await compound.ThreadsAsync(Ct));
        Assert.False(compound.Closed.IsCompleted);
        Assert.True(browser.Disposed);
    }

    [Fact]
    public async Task Independent_programs_end_one_by_one_and_the_session_ends_with_the_last()
    {
        // M14c: multiple startup projects, each program on its own adapter.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var second = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(first, "Api", independent: true);
        var events = new List<DapEvent>();
        var parts = new List<CompoundPartEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };
        compound.PartChanged += (_, e) =>
        {
            lock (parts)
            {
                parts.Add(e);
            }
        };
        await compound.AddAsync(second, "Worker", _ => Task.CompletedTask, Ct);
        Assert.Equal(["Api", "Worker"], compound.PartNames);
        Assert.Equal([new DapThread(M, "Api: Main Thread"), new DapThread(M + 1, "Worker: Main Thread")], await compound.ThreadsAsync(Ct));

        // Each program's process is reported; the second's exit becomes a line in the Debug Console.
        await first.RaiseAsync(DapEvents.Process, new ProcessEvent("api", 100), DapJsonContext.Default.ProcessEvent);
        await second.RaiseAsync(DapEvents.Process, new ProcessEvent("worker", 200), DapJsonContext.Default.ProcessEvent);
        Assert.Equal([100, 200], parts.Select(p => p.ProcessId));
        Assert.Single(events, e => e.Name == DapEvents.Process); // the primary's, for the session's process id

        await second.RaiseAsync(DapEvents.Exited, new ExitedEvent(3), DapJsonContext.Default.ExitedEvent);
        await second.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.Contains(Events(events, DapEvents.Output, DapJsonContext.Default.OutputEvent), o => o.Program == "Worker" && o.Output.StartsWith("The program has exited with code 3", StringComparison.Ordinal));
        Assert.DoesNotContain("disconnect True", first.Requests); // the other program goes on
        Assert.DoesNotContain(events, e => e.Name == DapEvents.Terminated);
        Assert.False(compound.Closed.IsCompleted);
        Assert.Contains(parts, p => p is { Name: "Worker", Ended: true, ExitCode: 3 });
        Assert.Equal([new DapThread(M, "Api: Main Thread")], await compound.ThreadsAsync(Ct));

        await first.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.Single(events, e => e.Name == DapEvents.Terminated);
        Assert.True(compound.Closed.IsCompleted);
    }

    [Fact]
    public async Task Ending_a_program_whose_session_ends_meanwhile_doesnt_throw()
    {
        // #547 (Linux smoke, run 45670700961): Terminate Process on the session's last program ends the session, which
        // cancels the token the end was given while the program's disconnect was still under way.
        var gate = new TaskCompletionSource();
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var last = new FakeAdapter([new DapThread(1, "Main Thread")]) { DisconnectGate = gate.Task };
        var session = new CompoundDebugAdapter(first, "Debuggee", independent: true);
        await session.AddAsync("Partner", _ => Task.FromResult<IDebugAdapter>(last), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 1, Ct);
        await session.EndPartAsync(0, Ct);

        using var ending = new CancellationTokenSource();
        var end = session.EndPartAsync(1, ending.Token);
        await WaitAsync(() => last.Requests.Contains("disconnect True"));
        ending.Cancel();
        await end;
        Assert.True(session.Closed.IsCompleted);
        gate.TrySetResult();
    }

    /// <summary>A macOS thread id: system-wide, it rises with uptime (24.2 million on a Mac up for 13 days), past an int once times 256.</summary>
    private const int MacTid = 24_211_502;

    [Fact]
    public async Task A_web_apps_group_nests_in_a_session_of_programs_with_ids_that_stay_within_an_int()
    {
        // #547: a web app's server and its page join a session of programs as one of them, a group of GroupSlots. Its
        // ids are multiplied by both sessions, so a thread's id is its number in its adapter, not the OS's (a macOS
        // thread id times 256 passed an int: #553's regression), and every request reaches the adapter it came from.
        var api = new FakeAdapter([new DapThread(MacTid, "Main Thread")]);
        var server = new FakeAdapter([new DapThread(MacTid + 1, "Main Thread")]);
        var page = new FakeAdapter([new DapThread(3, "localhost:5000/counter")]);
        var session = new CompoundDebugAdapter(api, "Api", independent: true) { NamesSoleProgram = false };
        var group = new CompoundDebugAdapter(server, "Server", slots: CompoundDebugAdapter.GroupSlots);
        Assert.Throws<ArgumentOutOfRangeException>(() => new CompoundDebugAdapter(server, "Server", slots: 1));
        await session.AddAsync("Web", _ => Task.FromResult<IDebugAdapter>(group), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 1, Ct);
        await group.AddAsync(page, "Browser", _ => Task.CompletedTask, Ct);
        Assert.Same(group, session.AdapterOf(1));
        Assert.Null(session.AdapterOf(2));

        var threads = await session.ThreadsAsync(Ct);
        Assert.Equal(["Api: Main Thread", "Web: Main Thread", "Web: Browser: localhost:5000/counter"], threads.Select(t => t.Name));
        Assert.All(threads, t => Assert.True(t.Id > 0));
        Assert.Equal([MacTid, MacTid + 1, 3], threads.Select(t => session.DisplayThreadId(t.Id)));
        Assert.Equal(threads, await session.ThreadsAsync(Ct)); // the same ids each time

        await session.ContinueAsync(threads[1].Id, Ct);
        Assert.Contains($"continue {MacTid + 1}", server.Requests);
        Assert.DoesNotContain(server.Requests, r => r.StartsWith("continue", StringComparison.Ordinal) && r != $"continue {MacTid + 1}");
        Assert.DoesNotContain(api.Requests, r => r.StartsWith("continue", StringComparison.Ordinal));
        await session.ContinueAsync(threads[0].Id, Ct);
        Assert.Contains($"continue {MacTid}", api.Requests);
        var frames = (await session.StackTraceAsync(threads[2].Id, 20, Ct)).StackFrames;
        Assert.Contains("stackTrace 3", page.Requests);
        await session.ScopesAsync(frames[0].Id, Ct);
        Assert.Contains("scopes 7", page.Requests);
        await Assert.ThrowsAsync<DapException>(() => session.StackTraceAsync((50 * CompoundDebugAdapter.MaxParts) + 1, 20, Ct)); // no such thread
    }

    [Fact]
    public async Task A_stop_on_a_macOS_thread_in_a_web_apps_server_reaches_its_thread()
    {
        // #553's regression: F5 of a web app debugged with its page is a group in a session of programs, and a stop on
        // a macOS thread (id 24 million) came out as tid × 256 wrapped to an int: "There's no thread N", N the thread
        // less 2^24, and the session never stopped (CompoundDebugTests, BlazorWebAppHotReloadDebugTests on macOS).
        var server = new FakeAdapter([new DapThread(MacTid, "Main Thread")]);
        var page = new FakeAdapter([new DapThread(1, "localhost:5000")]);
        var group = new CompoundDebugAdapter(server, "Server", slots: CompoundDebugAdapter.GroupSlots);
        var session = new CompoundDebugAdapter(group, "Web", independent: true);
        var events = new List<DapEvent>();
        session.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };
        await group.AddAsync(page, "Browser", _ => Task.CompletedTask, Ct);

        await server.RaiseAsync(DapEvents.Thread, new ThreadEvent("started", MacTid), DapJsonContext.Default.ThreadEvent);
        await server.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: MacTid), DapJsonContext.Default.StoppedEvent);
        var thread = Assert.Single(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent)).ThreadId!.Value;
        Assert.True(thread > 0);
        Assert.Equal(thread, Assert.Single(Events(events, DapEvents.Thread, DapJsonContext.Default.ThreadEvent)).ThreadId);
        Assert.Equal(MacTid, session.DisplayThreadId(thread));
        Assert.Equal(thread, Assert.Single(await session.ThreadsAsync(Ct), t => t.Name == "Web: Main Thread").Id);

        await session.StackTraceAsync(thread, 20, Ct);
        Assert.Contains($"stackTrace {MacTid}", server.Requests);
        await session.ContinueAsync(thread, Ct);
        Assert.Contains($"continue {MacTid}", server.Requests);
    }

    [Fact]
    public async Task The_session_disposes_every_programs_adapter_those_that_ended_before_it_too()
    {
        // #547: a page joined as a program, and js-debug's DAP server outlives its session unless its adapter is
        // disposed; a program ends as its adapter closes (Stop's disconnect), before the session is disposed.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var page = new FakeAdapter([new DapThread(1, "localhost:5000")]) { ClosesOnDispose = false };
        var session = new CompoundDebugAdapter(first, "Debuggee", independent: true);
        await session.AddAsync("Browser", _ => Task.FromResult<IDebugAdapter>(page), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 1, Ct);
        await page.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.False(page.Disposed);

        await session.DisposeAsync();
        Assert.True(page.Disposed);
        Assert.True(first.Disposed);
    }

    [Fact]
    public async Task Each_programs_output_carries_its_name_once_the_session_names_its_programs()
    {
        // #648: the Debug Console's picker and [Program] prefixes go by the program each output event names. A session of
        // one project (F5) names none until a second program joins, as its threads; a web app's group is one program, its
        // server's and its page's output both its; and a name an adapter sent itself isn't taken.
        var api = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var server = new FakeAdapter([new DapThread(2, "Main Thread")]);
        var page = new FakeAdapter([new DapThread(3, "localhost:5000")]);
        var session = new CompoundDebugAdapter(api, "Api", independent: true) { NamesSoleProgram = false };
        var events = new List<DapEvent>();
        session.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };

        await api.RaiseAsync(DapEvents.Output, new OutputEvent("alone\n", "stdout", Program: "Spoofed"), DapJsonContext.Default.OutputEvent);

        var group = new CompoundDebugAdapter(server, "Server", slots: CompoundDebugAdapter.GroupSlots);
        await session.AddAsync("Web", _ => Task.FromResult<IDebugAdapter>(group), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 1, Ct);
        await group.AddAsync(page, "Browser", _ => Task.CompletedTask, Ct);
        await api.RaiseAsync(DapEvents.Output, new OutputEvent("from the api\n", "stdout"), DapJsonContext.Default.OutputEvent);
        await server.RaiseAsync(DapEvents.Output, new OutputEvent("from the server\n", "stderr", Program: "Spoofed"), DapJsonContext.Default.OutputEvent);
        await page.RaiseAsync(DapEvents.Output, new OutputEvent("from the page\n", "console"), DapJsonContext.Default.OutputEvent);

        Assert.Equal(
            [(null, "alone\n"), ("Api", "from the api\n"), ("Web", "from the server\n"), ("Web", "from the page\n")],
            Events(events, DapEvents.Output, DapJsonContext.Default.OutputEvent).Select(o => (o.Program, o.Output)));
    }

    [Fact]
    public async Task The_threads_window_shows_each_programs_own_thread_ids()
    {
        // #547: every session is one of programs, whose thread ids encode the program's place; the Threads window shows
        // the program's own (the OS thread's), through a nested web app's group too.
        var api = new FakeAdapter([new DapThread(4242, "Main Thread")]);
        var server = new FakeAdapter([new DapThread(77, "Main Thread")]);
        var page = new FakeAdapter([new DapThread(3, "localhost:5000")]);
        var session = new CompoundDebugAdapter(api, "Api", independent: true) { NamesSoleProgram = false };
        var group = new CompoundDebugAdapter(server, "Server", slots: CompoundDebugAdapter.GroupSlots);
        await session.AddAsync("Web", _ => Task.FromResult<IDebugAdapter>(group), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 1, Ct);
        await group.AddAsync(page, "Browser", _ => Task.CompletedTask, Ct);

        var threads = await session.ThreadsAsync(Ct);
        Assert.Equal([4242, 77, 3], threads.Select(t => session.DisplayThreadId(t.Id)));
        Assert.NotEqual(4242, threads[0].Id); // the session's own ids route requests
        Assert.Equal(12345, ((IDebugAdapter)api).DisplayThreadId(12345)); // an adapter's ids are its own
    }

    [Fact]
    public async Task Stop_ends_the_launched_programs_and_detaches_from_the_attached_ones()
    {
        // #547: a session of programs holds launches and attaches; ending it terminates each launched program and leaves
        // each attached one running, whichever began the session.
        var attached = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var launched = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var session = new CompoundDebugAdapter(attached, "Service", independent: true, attached: true);
        Assert.True(session.AllAttached);
        await session.AddAsync("Client", _ => Task.FromResult<IDebugAdapter>(launched), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 1, Ct);
        Assert.False(session.AllAttached);

        await session.DisconnectAsync(terminateDebuggee: true, Ct);
        Assert.Contains("disconnect False", attached.Requests);
        Assert.Contains("disconnect True", launched.Requests);
    }

    [Fact]
    public async Task A_program_added_under_its_callers_index_is_reported_and_reached_by_it()
    {
        // The debug service numbers its programs before their adapters start (an Aspire AppHost's projects added at
        // once): a program joins under that index, whichever adapter started first, and its process, exit and ids are
        // the index's.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var third = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(first, "AppHost", independent: true);
        var parts = new List<CompoundPartEvent>();
        compound.PartChanged += (_, e) =>
        {
            lock (parts)
            {
                parts.Add(e);
            }
        };

        await compound.AddAsync("Worker", _ => Task.FromResult<IDebugAdapter>(third), _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 2, Ct);
        Assert.Equal([new DapThread(M, "AppHost: Main Thread"), new DapThread(M + 2, "Worker: Main Thread")], await compound.ThreadsAsync(Ct));
        await compound.ContinueAsync(M + 2, Ct);
        Assert.Contains("continue 1", third.Requests);
        Assert.DoesNotContain("continue 1", first.Requests);
        await Assert.ThrowsAsync<DapException>(() => compound.ContinueAsync(M + 1, Ct)); // no program at index 1

        await third.RaiseAsync(DapEvents.Process, new ProcessEvent("worker", 300), DapJsonContext.Default.ProcessEvent);
        await third.RaiseAsync(DapEvents.Exited, new ExitedEvent(4), DapJsonContext.Default.ExitedEvent);
        await third.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.Equal([new CompoundPartEvent("Worker", 2, 300, false, null), new CompoundPartEvent("Worker", 2, null, true, 4)], parts);

        // An index taken, or out of range, is refused before the adapter starts.
        var started = 0;
        Task<IDebugAdapter> Start(CancellationToken _)
        {
            started++;
            return Task.FromResult<IDebugAdapter>(new FakeAdapter([new DapThread(1, "Main Thread")]));
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => compound.AddAsync("Again", Start, _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 2, Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => compound.AddAsync("Primary", Start, _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: 0, Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => compound.AddAsync("Beyond", Start, _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: M, Ct));
        Assert.Equal(0, started);

        // Without one, a program takes the lowest free index.
        await compound.AddAsync("Api", Start, _ => Task.CompletedTask, static (_, _, _) => Task.FromResult(false), index: null, Ct);
        Assert.Equal(["AppHost", "Worker", "Api"], compound.PartNames);
        Assert.Contains(new DapThread(M + 1, "Api: Main Thread"), await compound.ThreadsAsync(Ct));
    }

    [Fact]
    public async Task A_reserved_place_keeps_the_session_open_when_the_first_program_ends_before_the_next_joins()
    {
        // Found on a loaded Windows runner: the first program exited before the second's adapter was ready, the session
        // ended, and the second's start was cancelled.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var second = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(first, "Partner", independent: true);
        compound.Reserve(1);
        var events = new List<DapEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };

        await first.RaiseAsync(DapEvents.Terminated, new ExitedEvent(7), DapJsonContext.Default.ExitedEvent);
        Assert.DoesNotContain(events, e => e.Name == DapEvents.Terminated);
        Assert.False(compound.Closed.IsCompleted);

        await compound.AddAsync(second, "Debuggee", _ => Task.CompletedTask, Ct);
        await compound.ReleaseAsync();
        Assert.False(compound.Closed.IsCompleted); // the second program runs

        await second.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.Single(events, e => e.Name == DapEvents.Terminated);
        Assert.True(compound.Closed.IsCompleted);
    }

    [Fact]
    public async Task Releasing_the_last_reserved_place_ends_a_session_whose_programs_all_ended()
    {
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(first, "Partner", independent: true);
        compound.Reserve(1);
        await first.RaiseAsync(DapEvents.Terminated, new ExitedEvent(7), DapJsonContext.Default.ExitedEvent);
        Assert.False(compound.Closed.IsCompleted);

        await compound.ReleaseAsync(); // the second program couldn't start
        Assert.True(compound.Closed.IsCompleted);
    }

    [Fact]
    public async Task An_independent_programs_stop_still_waits_for_the_one_shown()
    {
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var second = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(first, "Api", independent: true);
        var events = new List<DapEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };
        await compound.AddAsync(second, "Worker", _ => Task.CompletedTask, Ct);
        await first.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await second.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Equal([M], Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Select(s => s.ThreadId));

        // The shown program ends: the waiting stop shows.
        await first.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        await WaitAsync(() => Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Length == 2);
        Assert.Equal(M + 1, Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent)[1].ThreadId);
    }

    private static async Task<(CompoundDebugAdapter Compound, FakeAdapter Api, FakeAdapter Worker, List<DapEvent> Events)> ProgramsAsync(bool breakAll, FakeAdapter? worker = null)
    {
        var api = new FakeAdapter([new DapThread(1, "Main Thread")]);
        worker ??= new FakeAdapter([new DapThread(1, "Main Thread")]);
        var compound = new CompoundDebugAdapter(api, "Api", independent: true) { BreakAllOnStop = breakAll };
        var events = new List<DapEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };
        await compound.AddAsync(worker, "Worker", _ => Task.CompletedTask, Ct);
        return (compound, api, worker, events);
    }

    private static int Count(FakeAdapter adapter, string request)
    {
        lock (adapter.Requests)
        {
            return adapter.Requests.Count(r => r == request);
        }
    }

    [Fact]
    public async Task A_stop_in_one_program_pauses_the_others_and_they_go_on_with_it()
    {
        // M58: as the classic IDE's "Break all processes when one process breaks".
        var (compound, api, worker, events) = await ProgramsAsync(breakAll: true);
        await using var session = compound;
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await WaitAsync(() => Requested(worker, "pause 0"));
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("pause", ThreadId: 1), DapJsonContext.Default.StoppedEvent);

        // Only the breakpoint shows; the paused program's threads can be read meanwhile.
        Assert.Equal([M], Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Select(s => s.ThreadId));
        await compound.StackTraceAsync(M + 1, 20, Ct);
        Assert.True(Requested(worker, "stackTrace 1"));

        // A step: the other program runs during it, and pauses again at its end.
        await compound.NextAsync(M, Ct);
        Assert.True(Requested(api, "next 1"));
        Assert.Equal(1, Count(worker, "continue 1"));
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("step", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await WaitAsync(() => Count(worker, "pause 0") == 2);
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("pause", ThreadId: 1), DapJsonContext.Default.StoppedEvent);

        // Continue: both go on, and the pause never showed as a stop of its own.
        await compound.ContinueAsync(M, Ct);
        Assert.True(Requested(api, "continue 1"));
        Assert.Equal(2, Count(worker, "continue 1"));
        await Task.Delay(100, Ct);
        Assert.Equal(["breakpoint", "step"], Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Select(s => s.Reason));
    }

    [Fact]
    public async Task A_program_that_pauses_after_the_stopped_one_went_on_goes_on_too()
    {
        var gate = new TaskCompletionSource();
        var (compound, api, worker, events) = await ProgramsAsync(breakAll: true, new FakeAdapter([new DapThread(1, "Main Thread")]) { PauseGate = gate.Task });
        await using var session = compound;
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await compound.ContinueAsync(M, Ct); // before the other program paused
        gate.SetResult();
        await WaitAsync(() => Requested(worker, "pause 0"));
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("pause", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await WaitAsync(() => Requested(worker, "continue 1"));
        Assert.Single(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent));
    }

    [Fact]
    public async Task A_step_in_a_program_paused_for_another_lets_the_stopped_one_go_on_and_shows_the_steps_end()
    {
        var (compound, api, worker, events) = await ProgramsAsync(breakAll: true);
        await using var session = compound;
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await WaitAsync(() => Requested(worker, "pause 0"));
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("pause", ThreadId: 1), DapJsonContext.Default.StoppedEvent);

        // The user selects the paused program's thread and steps there.
        await compound.NextAsync(M + 1, Ct);
        Assert.True(Requested(worker, "next 1"));
        Assert.True(Requested(api, "continue 1"));
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("step", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Equal([M, M + 1], Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Select(s => s.ThreadId));
        await WaitAsync(() => Requested(api, "pause 0"));
    }

    [Fact]
    public async Task Two_programs_at_breakpoints_show_one_after_the_other()
    {
        var (compound, api, worker, events) = await ProgramsAsync(breakAll: true, new FakeAdapter([new DapThread(1, "Main Thread")]) { PauseError = new DapException("pause", "The program is stopped.") });
        await using var session = compound;
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Single(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent));

        // Continue from the first: the second's own stop shows (it isn't continued), and the first pauses for it.
        await compound.ContinueAsync(M, Ct);
        await WaitAsync(() => Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Length == 2);
        Assert.Equal(M + 1, Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent)[1].ThreadId);
        Assert.False(Requested(worker, "continue 1"));
        await WaitAsync(() => Requested(api, "pause 0"));
    }

    [Fact]
    public async Task A_program_whose_debugger_cant_pause_for_another_keeps_running()
    {
        // netcoredbg: on Windows a program it paused for another's stop never went on (PR #323's run 43035898820).
        var (compound, api, worker, events) = await ProgramsAsync(breakAll: true, new FakeAdapter([new DapThread(1, "Main Thread")]) { Capabilities = new() });
        await using var session = compound;
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await compound.ContinueAsync(M, Ct);
        await Task.Delay(100, Ct);
        Assert.False(Requested(worker, "pause 0"));
        Assert.False(Requested(worker, "continue 1"));

        // Its own stop still pauses the program that can.
        await worker.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await WaitAsync(() => Requested(api, "pause 0"));
        Assert.Equal(2, Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent).Length);
    }

    [Fact]
    public async Task With_the_setting_off_a_stop_leaves_the_other_programs_running()
    {
        var (compound, api, worker, _) = await ProgramsAsync(breakAll: false);
        await using var session = compound;
        await api.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        await compound.NextAsync(M, Ct);
        await Task.Delay(100, Ct);
        Assert.False(Requested(worker, "pause 0"));
        Assert.False(Requested(worker, "continue 1"));
    }

    private static bool Requested(FakeAdapter adapter, string request)
    {
        lock (adapter.Requests)
        {
            return adapter.Requests.Contains(request);
        }
    }

    [Fact]
    public async Task A_program_still_starting_holds_up_neither_the_threads_nor_another_programs_stop()
    {
        // netcoredbg answers configurationDone once the program's runtime started (up to its 5 seconds), and every
        // request waits behind it: the first program's stop, which lists the threads, waited for the second's start.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var configured = new TaskCompletionSource();
        var second = new FakeAdapter([new DapThread(1, "Main Thread")]) { ConfigurationDoneGate = configured.Task };
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);
        var joining = compound.AddAsync(second, "Worker", _ => Task.CompletedTask, Ct);
        await WaitAsync(() => Requested(second, "configurationDone"));

        Assert.Equal([new DapThread(M, "App: Main Thread")], await compound.ThreadsAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.False(Requested(second, "threads"));

        // A program that stopped while starting (an early breakpoint) lists its threads, as one that joined does.
        await second.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Equal(2, (await compound.ThreadsAsync(Ct)).Length);
        configured.SetResult();
        await joining;
        Assert.Equal([new DapThread(M, "App: Main Thread"), new DapThread(M + 1, "Worker: Main Thread")], await compound.ThreadsAsync(Ct));
    }

    [Fact]
    public async Task Break_all_leaves_out_a_program_still_starting_and_pauses_the_others()
    {
        // A program joining the session (a later startup project, or one whose start is made again in its place) isn't
        // attached yet, and netcoredbg's Break All waits until it is (DebugAdapter.PauseAsync, up to a minute). Waiting
        // for it held up the next program's pause, and stopped the joining one once attached, after the session may have
        // gone on.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var configured = new TaskCompletionSource();
        var attached = new TaskCompletionSource();
        var joining = new FakeAdapter([new DapThread(1, "Main Thread")]) { ConfigurationDoneGate = configured.Task, PauseGate = attached.Task };
        var last = new FakeAdapter([new DapThread(1, "Main Thread")]);
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);
        var log = new List<string>();
        compound.Log += (_, line) =>
        {
            lock (log)
            {
                log.Add(line);
            }
        };
        var adding = compound.AddAsync(joining, "Worker", _ => Task.CompletedTask, Ct);
        await WaitAsync(() => Requested(joining, "configurationDone"));
        await compound.AddAsync(last, "Api", _ => Task.CompletedTask, Ct);

        await compound.PauseAsync(0, Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(Requested(first, "pause 0"));
        Assert.True(Requested(last, "pause 0"));
        Assert.False(Requested(joining, "pause 0"));
        lock (log)
        {
            Assert.Contains("[Worker] Not paused: it's still starting.", log);
        }

        // Once it joined, Break All pauses it too.
        configured.SetResult();
        attached.SetResult();
        await adding;
        await compound.PauseAsync(0, Ct);
        Assert.True(Requested(joining, "pause 0"));
    }

    [Fact]
    public async Task Break_all_and_the_threads_leave_out_a_program_whose_attach_goes_on_after_its_configuration()
    {
        // A program in the terminal or a console window is attached to only after configurationDone (DebugService's held
        // launch), and that attach can wait a minute more for netcoredbg (DebugAdapter.AttachAsync). Break All meanwhile
        // waited for it, then stopped it once attached, after the user may have continued the others.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var launched = new TaskCompletionSource();
        var attached = new TaskCompletionSource();
        var joining = new FakeAdapter([new DapThread(1, "Main Thread")]) { PauseGate = attached.Task };
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);
        var log = new List<string>();
        compound.Log += (_, line) =>
        {
            lock (log)
            {
                log.Add(line);
            }
        };
        var adding = compound.AddAsync(joining, "Worker", _ => launched.Task, Ct);
        await WaitAsync(() => Requested(joining, "configurationDone"));

        await compound.PauseAsync(0, Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(Requested(first, "pause 0"));
        Assert.False(Requested(joining, "pause 0"));
        lock (log)
        {
            Assert.Contains("[Worker] Not paused: it's still starting.", log);
        }

        Assert.Equal([new DapThread(M, "App: Main Thread")], await compound.ThreadsAsync(Ct).WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.False(Requested(joining, "threads"));

        // Once its attach is answered, it has joined: Break All pauses it too.
        launched.SetResult();
        attached.SetResult();
        await adding;
        await compound.PauseAsync(0, Ct);
        Assert.True(Requested(joining, "pause 0"));
    }

    [Fact]
    public async Task Break_all_waits_for_the_first_program_to_be_attached_to()
    {
        // The first program starts with the session, and no other program has joined yet: as in a session of one program,
        // Break All waits until netcoredbg has attached to it (DebugAdapter.PauseAsync, up to a minute), then stops it.
        var attached = new TaskCompletionSource();
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]) { PauseGate = attached.Task };
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);

        var pausing = compound.PauseAsync(0, Ct);
        await Task.Delay(100, Ct);
        Assert.False(pausing.IsCompleted);

        attached.SetResult();
        await pausing.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.True(Requested(first, "pause 0"));
    }

    [Fact]
    public async Task Break_all_goes_on_past_a_program_whose_adapter_ended_meanwhile()
    {
        // A program ending as Break All reaches it: its adapter's connection closes before the session sees it end.
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]) { PauseError = new DapConnectionLostException("The debug adapter ended.") };
        var second = new FakeAdapter([new DapThread(1, "Main Thread")]);
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);
        var log = new List<string>();
        compound.Log += (_, line) =>
        {
            lock (log)
            {
                log.Add(line);
            }
        };
        await compound.AddAsync(second, "Worker", _ => Task.CompletedTask, Ct);

        await compound.PauseAsync(0, Ct);

        Assert.True(Requested(second, "pause 0"));
        lock (log)
        {
            Assert.Contains("[App] Pause failed: The debug adapter ended.", log);
        }
    }

    [Fact]
    public async Task A_line_about_one_program_names_it_on_the_program_log_and_isnt_a_line_of_the_sessions()
    {
        // The Debug Console shows a line about one program in that program's view (#648). Written to the session's log
        // with "[App]" before it, it was a shared line, in every program's view with its prefix (DebugSessionsTests on
        // Windows CI, run 46835732387: "[Partner] Not paused with the other program" in Partner's view).
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]) { PauseError = new DapConnectionLostException("The debug adapter ended.") };
        var second = new FakeAdapter([new DapThread(1, "Main Thread")]);
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);
        var log = new List<string>();
        var programs = new List<CompoundProgramLog>();
        compound.Log += (_, line) =>
        {
            lock (log)
            {
                log.Add(line);
            }
        };
        compound.ProgramLog += (_, line) =>
        {
            lock (programs)
            {
                programs.Add(line);
            }
        };
        await compound.AddAsync(second, "Worker", _ => Task.CompletedTask, Ct);
        first.RaiseLog("a line of the first adapter's own");
        second.RaiseLog("a line of the second adapter's own");

        await compound.PauseAsync(0, Ct);

        lock (programs)
        {
            Assert.Contains(new CompoundProgramLog("App", "Pause failed: The debug adapter ended."), programs);
            Assert.Contains(new CompoundProgramLog("App", "a line of the first adapter's own"), programs);
            Assert.Contains(new CompoundProgramLog("Worker", "a line of the second adapter's own"), programs);
        }

        lock (log)
        {
            Assert.DoesNotContain(log, line => line.Contains("Pause failed", StringComparison.Ordinal) || line.Contains("adapter's own", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task A_start_made_again_keeps_the_programs_place_and_drops_the_abandoned_attempt()
    {
        var first = new FakeAdapter([new DapThread(1, "Main Thread")]);
        var timedOut = new FakeAdapter([new DapThread(1, "Main Thread")]) { ConfigurationDoneError = "Failed command 'configurationDone' : 0x80004005" };
        var started = new FakeAdapter([new DapThread(1, "Main Thread")]);
        await using var compound = new CompoundDebugAdapter(first, "App", independent: true);
        var events = new List<DapEvent>();
        compound.EventReceived += e =>
        {
            lock (events)
            {
                events.Add(e);
            }

            return Task.CompletedTask;
        };
        var changes = new List<CompoundPartEvent>();
        compound.PartChanged += (_, e) =>
        {
            lock (changes)
            {
                changes.Add(e);
            }
        };
        await compound.SetBreakpointsAsync("/app/Worker.cs", [new SourceBreakpoint(3)], Ct);

        var adapters = new Queue<FakeAdapter>([timedOut, started]);
        var attempts = new List<(Exception Error, int Attempt)>();
        await compound.AddAsync(
            "Worker",
            _ => Task.FromResult<IDebugAdapter>(adapters.Dequeue()),
            _ => Task.CompletedTask,
            (adapter, error, attempt) =>
            {
                attempts.Add((error, attempt));
                return Task.FromResult(true);
            },
            index: null,
            Ct);

        // One failed attempt, undone: disposed, its end and events no longer the session's.
        var (failure, number) = Assert.Single(attempts);
        Assert.Equal(1, number);
        Assert.Contains("0x80004005", failure.Message, StringComparison.Ordinal);
        Assert.True(timedOut.Disposed);
        await timedOut.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1), DapJsonContext.Default.StoppedEvent);
        Assert.Empty(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent));
        Assert.DoesNotContain(changes, c => c.Ended);

        // The second attempt took the program's place (index 1) and got the session's breakpoints.
        Assert.Equal(["App", "Worker"], compound.PartNames);
        Assert.True(Requested(started, "setBreakpoints /app/Worker.cs 3"));
        Assert.Equal([new DapThread(M, "App: Main Thread"), new DapThread(M + 1, "Worker: Main Thread")], await compound.ThreadsAsync(Ct));
        await started.RaiseAsync(DapEvents.Stopped, new StoppedEvent("breakpoint", ThreadId: 1, HitBreakpointIds: [started.LastBreakpointIds[0]]), DapJsonContext.Default.StoppedEvent);
        var stop = Assert.Single(Events(events, DapEvents.Stopped, DapJsonContext.Default.StoppedEvent));
        Assert.Equal(M + 1, stop.ThreadId);
        Assert.Equal([1], stop.HitBreakpointIds!);
    }

    [Fact]
    public async Task Ending_one_program_alone_returns_after_its_end_is_reported_even_when_its_own_end_came_first()
    {
        // The program's own end (its adapter's Closed, on the thread pool) and EndPartAsync race to end it; the first one
        // reports it. EndPartAsync returned as soon as it saw the program ended, before that report (macOS CI, run
        // 43597436045: the test below found no "ended" event right after EndPartAsync).
        var adapters = new[] { new FakeAdapter([new DapThread(1, "Main Thread")]), new FakeAdapter([new DapThread(1, "Main Thread")]) { AfterClose = TimeSpan.FromMilliseconds(200) } };
        var compound = new CompoundDebugAdapter(adapters[0], "Service 0", independent: true);
        await compound.AddAsync(adapters[1], "Service 1", _ => Task.CompletedTask, Ct);
        var reported = 0;
        compound.PartChanged += (_, e) =>
        {
            if (e.Ended)
            {
                Thread.Sleep(400); // the report takes longer than the disconnect
                Volatile.Write(ref reported, 1);
            }
        };

        await compound.EndPartAsync(1, Ct);
        Assert.Equal(1, Volatile.Read(ref reported));
        Assert.False(compound.Closed.IsCompleted);
    }

    [Fact]
    public async Task A_session_holds_every_service_of_an_app_and_ends_one_alone_while_the_others_run()
    {
        // M63 (ADR 0102): every .NET service of a compose app, or every project of an AppHost, in one session (eight
        // programs at most before); one of them ends alone (a service stopped, detached or restarted), its adapter
        // disconnected and disposed, and the others go on.
        Assert.True(M >= 64);
        var adapters = Enumerable.Range(0, 20).Select(_ => new FakeAdapter([new DapThread(1, "Main Thread")])).ToList();
        var compound = new CompoundDebugAdapter(adapters[0], "Service 0", independent: true);
        var parts = new List<CompoundPartEvent>();
        compound.PartChanged += (_, e) =>
        {
            lock (parts)
            {
                parts.Add(e);
            }
        };
        for (var i = 1; i < adapters.Count; i++)
        {
            await compound.AddAsync(adapters[i], $"Service {i}", _ => Task.CompletedTask, Ct);
        }

        Assert.Equal(20, (await compound.ThreadsAsync(Ct)).Length);
        await compound.ContinueAsync(M + 19, Ct);
        Assert.Contains("continue 1", adapters[19].Requests);
        Assert.DoesNotContain("continue 1", adapters[3].Requests);

        await compound.EndPartAsync(19, Ct);
        Assert.Contains("disconnect True", adapters[19].Requests);
        Assert.True(adapters[19].Disposed);
        Assert.Contains(parts, p => p is { Name: "Service 19", Index: 19, Ended: true });
        Assert.DoesNotContain(adapters.Take(19), a => a.Requests.Contains("disconnect True"));
        Assert.False(compound.Closed.IsCompleted);
        Assert.Equal(19, (await compound.ThreadsAsync(Ct)).Length);
        await compound.EndPartAsync(19, Ct); // ended already: nothing more

        // A restart holds the session open while the program is the only one left, and its new start joins.
        for (var i = 1; i < 19; i++)
        {
            await compound.EndPartAsync(i, Ct);
        }

        compound.Reserve(1);
        await compound.EndPartAsync(0, Ct);
        Assert.False(compound.Closed.IsCompleted);
        var again = new FakeAdapter([new DapThread(1, "Main Thread")]);
        await compound.AddAsync(again, "Service 0", _ => Task.CompletedTask, Ct);
        await compound.ReleaseAsync();
        Assert.False(compound.Closed.IsCompleted);
        Assert.Equal([new DapThread(M + 20, "Service 0: Main Thread")], await compound.ThreadsAsync(Ct)); // a place of its own: the ended ones keep theirs

        await again.RaiseAsync(DapEvents.Terminated, new ExitedEvent(0), DapJsonContext.Default.ExitedEvent);
        Assert.True(compound.Closed.IsCompleted);

        // A session of programs that end with each other ends no one of them alone.
        var server = new CompoundDebugAdapter(new FakeAdapter([new DapThread(1, "Main Thread")]), "Server");
        await Assert.ThrowsAsync<InvalidOperationException>(() => server.EndPartAsync(0, Ct));
    }

    /// <summary>An adapter that records its requests: thread 1, frame 7, scope reference 9.</summary>
    internal sealed class FakeAdapter(DapThread[] threads) : IDebugAdapter
    {
        private readonly TaskCompletionSource _closed = new();
        private int _nextBreakpoint = 100;

        public List<string> Requests { get; } = [];

        public bool Binds { get; init; } = true;

        /// <summary><c>configurationDone</c> answers once this completes (netcoredbg waits for the program's runtime).</summary>
        public Task ConfigurationDoneGate { get; init; } = Task.CompletedTask;

        /// <summary><c>configurationDone</c> fails with this message (netcoredbg didn't see the runtime start in time).</summary>
        public string? ConfigurationDoneError { get; init; }

        /// <summary>A pause answers once this completes (netcoredbg's Break All waits until it has attached).</summary>
        public Task PauseGate { get; init; } = Task.CompletedTask;

        /// <summary>A pause fails with this.</summary>
        public Exception? PauseError { get; init; }

        public int[] LastBreakpointIds { get; private set; } = [];

        public bool Disposed { get; private set; }

        /// <summary>Its end (<see cref="Closed"/>) comes with its dispose; when false, only with <see cref="Close"/>.</summary>
        public bool ClosesOnDispose { get; init; } = true;

        public void Close() => _closed.TrySetResult();

        /// <summary>What <see cref="Describe"/> says: "settled" once <see cref="SettleAsync"/> ran (the session-end diagnostic).</summary>
        public string Description { get; private set; } = "not settled";

        public string Describe() => Description;

        public Task SettleAsync(TimeSpan wait)
        {
            Description = "settled";
            return Task.CompletedTask;
        }

        public Task DisconnectGate { get; init; } = Task.CompletedTask;

        public Capabilities Capabilities { get; init; } = new() { SupportsBreakWithOtherPrograms = true };

        public Task Initialized => Task.CompletedTask;

        public Task Closed => _closed.Task;

        public event Func<DapEvent, Task>? EventReceived;

        public event EventHandler<string>? Log;

        public void RaiseLog(string line) => Log?.Invoke(this, line);

        public Task RaiseAsync<T>(string name, T body, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type) =>
            EventReceived?.Invoke(new DapEvent(name, JsonSerializer.SerializeToElement(body, type))) ?? Task.CompletedTask;

        private Task Record(string request)
        {
            lock (Requests)
            {
                Requests.Add(request);
            }

            Log?.Invoke(this, request);
            return Task.CompletedTask;
        }

        public async Task ConfigurationDoneAsync(CancellationToken cancellationToken)
        {
            await Record("configurationDone");
            await ConfigurationDoneGate.WaitAsync(cancellationToken);
            if (ConfigurationDoneError is { } error)
            {
                throw new DapException("configurationDone", error);
            }
        }

        public async Task<Breakpoint[]> SetBreakpointsAsync(string path, SourceBreakpoint[] breakpoints, CancellationToken cancellationToken)
        {
            await Record($"setBreakpoints {path} {string.Join(",", breakpoints.Select(b => b.Line))}");
            LastBreakpointIds = [.. breakpoints.Select(_ => _nextBreakpoint++)];
            return [.. breakpoints.Select((b, i) => new Breakpoint(LastBreakpointIds[i], Binds, Line: b.Line))];
        }

        public Task<Breakpoint[]> SetFunctionBreakpointsAsync(FunctionBreakpoint[] breakpoints, CancellationToken cancellationToken) =>
            Task.FromResult<Breakpoint[]>([.. breakpoints.Select(_ => new Breakpoint(Verified: Binds))]);

        public Task SetExceptionBreakpointsAsync(string[] filters, CancellationToken cancellationToken, ExceptionFilterOptions[]? options = null) =>
            Record("setExceptionBreakpoints " + string.Join(",", filters));

        public Task ContinueAsync(int threadId, CancellationToken cancellationToken) => Record($"continue {threadId}");

        public Task NextAsync(int threadId, CancellationToken cancellationToken) => Record($"next {threadId}");

        public Task StepInAsync(int threadId, CancellationToken cancellationToken) => Record($"stepIn {threadId}");

        public Task StepOutAsync(int threadId, CancellationToken cancellationToken) => Record($"stepOut {threadId}");

        public async Task PauseAsync(int threadId, CancellationToken cancellationToken)
        {
            await PauseGate.WaitAsync(cancellationToken);
            if (PauseError is { } error)
            {
                throw error;
            }

            await Record($"pause {threadId}");
        }

        public async Task<DapThread[]> ThreadsAsync(CancellationToken cancellationToken)
        {
            await Record("threads");
            return threads;
        }

        public async Task<StackTraceResponse> StackTraceAsync(int threadId, int levels, CancellationToken cancellationToken)
        {
            await Record($"stackTrace {threadId}");
            return new StackTraceResponse([new StackFrame(7, "Counter.OnInitialized", new Source("Counter.razor", "/app/Counter.razor"), 12, 1)]);
        }

        public async Task<Scope[]> ScopesAsync(int frameId, CancellationToken cancellationToken)
        {
            await Record($"scopes {frameId}");
            return [new Scope("Locals", 9)];
        }

        public async Task<Variable[]> VariablesAsync(int variablesReference, CancellationToken cancellationToken)
        {
            await Record($"variables {variablesReference}");
            return [new Variable("count", "1", "int")];
        }

        public async Task<EvaluateResponse> EvaluateAsync(string expression, int? frameId, string context, CancellationToken cancellationToken)
        {
            await Record($"evaluate {expression} {frameId}");
            return new EvaluateResponse(expression);
        }

        public Task<SetVariableResponse> SetVariableAsync(int variablesReference, string name, string value, CancellationToken cancellationToken) =>
            Task.FromResult(new SetVariableResponse(value));

        public Task<SetExpressionResponse> SetExpressionAsync(string expression, string value, int? frameId, CancellationToken cancellationToken) =>
            Task.FromResult(new SetExpressionResponse(value));

        public Task<ExceptionInfoResponse> ExceptionInfoAsync(int threadId, CancellationToken cancellationToken) =>
            Task.FromResult(new ExceptionInfoResponse("Error"));

        public async Task DisconnectAsync(bool terminateDebuggee, CancellationToken cancellationToken)
        {
            await Record($"disconnect {terminateDebuggee}");
            await DisconnectGate.WaitAsync(cancellationToken);
            _closed.TrySetResult();
            if (AfterClose > TimeSpan.Zero)
            {
                await Task.Delay(AfterClose, cancellationToken); // its end through Closed starts first
            }
        }

        /// <summary>How long a disconnect takes after its program's end (Closed) is out.</summary>
        public TimeSpan AfterClose { get; init; }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            if (ClosesOnDispose)
            {
                _closed.TrySetResult();
            }

            return ValueTask.CompletedTask;
        }
    }
}
