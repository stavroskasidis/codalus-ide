using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Codalus.Debugging;

/// <summary>
/// Several adapters as one debug session (ADR 0027): an ASP.NET Core server under netcoredbg and its page in the
/// browser under vscode-js-debug. The first adapter is the primary: it is launched and configured with the session;
/// the others join later (<see cref="AddAsync"/>, once the server listens) and get the session's breakpoints and
/// exception settings replayed.
/// <list type="bullet">
/// <item>Frame ids and variable references are the adapters' own times <see cref="MaxParts"/> plus the adapter's
/// index, so a request goes to the adapter its id came from. A thread's id is its number in its adapter (the order the
/// session first saw it in, from 1) times that plus the index: an adapter's thread ids are the OS's, which on macOS are
/// system-wide and pass 2^24 after days of uptime, too big to multiply (#553's regression). Breakpoint ids are this class's own; a breakpoint is bound when any
/// adapter bound it.</item>
/// <item>One stop shows at a time. A stop in another adapter while one shows waits, and shows once the shown one
/// resumes. Pause pauses every adapter but one still joining, and Continue from a pause continues every paused one.</item>
/// <item>The session ends when any adapter ends: closing the browser stops the server, as stopping the server closes
/// the browser.</item>
/// <item>The primary may be attached to a program it didn't start (a Blazor Web App's server under <c>dotnet watch</c>,
/// #75): <see cref="DetachPrimaryAsync"/> leaves that program running and closes the others, and
/// <see cref="ExcludeFromPart"/> keeps a file's breakpoints out of one adapter (the server runs the code it started with).</item>
/// </list>
/// With <c>independent</c> (M14c, multiple startup projects), each adapter debugs a program of its own: the session
/// ends when the last one ends, every thread is named after its program, and <see cref="PartChanged"/> reports each
/// program's process and exit. With <see cref="BreakAllOnStop"/> (M58) a stop in one program pauses the others, as
/// the classic IDE does: their threads and values can be read while the stop shows, and they go on with it (Continue,
/// and during a step, at whose end they pause again).
/// </summary>
public sealed class CompoundDebugAdapter : IDebugAdapter
{
    /// <summary>
    /// The most adapters one session holds (ids keep the index in their low bits). 64 since M63 (ADR 0102): every .NET
    /// service of a compose file, every project of an Aspire AppHost, and their restarts (an ended program keeps its
    /// place). The adapters' frame ids and variable references are small counters, so 64 times them stays an int; their
    /// thread ids are the OS's, which the session numbers instead (<see cref="ThreadId"/>).
    /// </summary>
    public const int MaxParts = 64;

    /// <summary>The adapters of a web app's server and its page, nested in a session of independent programs (#547): room for both, and a restarted page.</summary>
    public const int GroupSlots = 4;

    /// <summary>How many adapters this session holds: the factor of its ids (<see cref="MaxParts"/>, or <see cref="GroupSlots"/> for a nested one).</summary>
    private readonly int _slots;

    /// <summary>How many adapters this session holds (<see cref="MaxParts"/>, or <see cref="GroupSlots"/>).</summary>
    public int Slots => _slots;

    private readonly Lock _gate = new();
    private readonly List<Part> _parts = [];
    private readonly Dictionary<string, (SourceBreakpoint[] Specs, int[] Ids)> _breakpoints = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, Dictionary<int, Breakpoint>> _states = [];
    private readonly Dictionary<(int Part, string Path), string> _excluded = new(ExclusionComparer.Instance);
    private readonly Queue<(Part Part, StoppedEvent Stop)> _waiting = new();
    private readonly SemaphoreSlim _raising = new(1, 1);
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private FunctionBreakpoint[]? _functions;

    /// <summary>The session's ids of <see cref="_functions"/>, which each adapter's own map to (<see cref="Part.Ids"/>), as a file's breakpoints'.</summary>
    private int[] _functionIds = [];
    private (string[] Filters, ExceptionFilterOptions[]? Options)? _exceptions;
    private Part? _shown;
    private string? _shownReason;
    private int _nextId;
    private int _ending;
    private int _reserved;
    private int _detaching;

    /// <param name="slots">
    /// How many adapters it holds, and the factor its ids are the adapters' own times (<see cref="MaxParts"/> by default).
    /// A web app's server and its page, which join a session of independent programs as one of them (#547, ADR 0109),
    /// take <see cref="GroupSlots"/>: nested, the ids are multiplied by both, which stays an int for the adapters' small
    /// counters (a thread's id is its number in the session, <see cref="ThreadId"/>).
    /// </param>
    /// <param name="attached">The primary's program was attached to: the session's Stop detaches from it (#547).</param>
    public CompoundDebugAdapter(IDebugAdapter primary, string name, bool independent = false, int slots = MaxParts, bool attached = false)
    {
        if (slots is < 2 or > MaxParts)
        {
            throw new ArgumentOutOfRangeException(nameof(slots), slots, $"A session holds from 2 to {MaxParts} adapters.");
        }

        Primary = primary;
        Independent = independent;
        _slots = slots;
        var part = new Part(primary, name, 0) { Attached = attached };
        Attach(part);
        _ = independent
            ? primary.Closed.ContinueWith(_ => EndAsync(part), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap()
            : primary.Closed.ContinueWith(_ => Volatile.Read(ref _detaching) == 0 && _closed.TrySetResult(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>
    /// Holds an independent session open for <paramref name="count"/> programs still being added: without it, the first
    /// program ending before the next one joined ended the session and cancelled the next one's start (seen on a loaded
    /// Windows runner). Each reservation is released once its program joined or failed to.
    /// </summary>
    public void Reserve(int count) => Interlocked.Add(ref _reserved, count);

    /// <summary>Releases one <see cref="Reserve"/>d place; the session ends here when every program has already ended.</summary>
    public async Task ReleaseAsync()
    {
        bool last;
        lock (_gate)
        {
            last = Interlocked.Decrement(ref _reserved) <= 0 && _parts.All(p => p.Ended);
        }

        if (last && Independent)
        {
            await EndSessionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Each adapter debugs a program of its own, and the session lasts until the last one ends (multiple startup projects).</summary>
    public bool Independent { get; }

    /// <summary>
    /// In an independent session (M58): when a program stops (a breakpoint, a step's end, an exception), the others are
    /// paused, and they go on when it does. A program still starting is left out, as by <see cref="PauseAsync"/>, and so
    /// is one whose debugger doesn't say it can (<see cref="Capabilities.SupportsBreakWithOtherPrograms"/>: netcoredbg).
    /// </summary>
    public bool BreakAllOnStop { get; set; }

    /// <summary>
    /// In an independent session: whether its threads carry their program's name (<c>App: Main Thread</c>) while it has
    /// only one program. True for multiple startup projects, an AppHost's and compose's sessions; false for one
    /// project's F5 (#547), which is a session of one program so that a project started from Solution Explorer
    /// (Debug → Start New Instance) can join it: its threads are named as in any one-program session until a second
    /// program joins, and from then on by their program.
    /// </summary>
    public bool NamesSoleProgram { get; init; } = true;

    /// <summary>Whether a program's threads and exit carry its name: an independent session's, once it names them (<see cref="NamesSoleProgram"/>).</summary>
    public bool NamesPrograms
    {
        get
        {
            lock (_gate)
            {
                return Independent && (NamesSoleProgram || _parts.Count > 1);
            }
        }
    }

    /// <summary>A program of an independent session started (its process id) or ended (its exit code).</summary>
    public event EventHandler<CompoundPartEvent>? PartChanged;

    /// <summary>The adapters' names, in the order they joined.</summary>
    public IReadOnlyList<string> PartNames
    {
        get
        {
            lock (_gate)
            {
                return [.. _parts.Select(p => p.Name)];
            }
        }
    }

    private sealed class Part(IDebugAdapter adapter, string name, int index)
    {
        /// <summary>Its adapter: a new one each time its start is made again.</summary>
        public IDebugAdapter Adapter { get; set; } = adapter;

        /// <summary>
        /// It is joining the session and hasn't started yet: until <c>configurationDone</c> is answered, which netcoredbg
        /// does once the program's runtime started (up to its 5 seconds), holding every request behind it, and its launch
        /// or attach too (a program in the terminal is attached to after <c>configurationDone</c>, and netcoredbg can
        /// take a minute more for it, see <see cref="DebugAdapter.AttachAsync(AttachArguments, CancellationToken)"/>).
        /// </summary>
        public bool Starting { get; set; }

        public string Name { get; } = name;

        public int Index { get; } = index;

        /// <summary>Its program was attached to: the session's Stop detaches from it, and ends the launched ones (#547).</summary>
        public bool Attached { get; init; }

        /// <summary>1 once its adapter was disposed (<see cref="DisposePartAsync"/>): once, whether it ended alone or with the session.</summary>
        public int Disposed;

        /// <summary>This adapter's breakpoint ids → the session's.</summary>
        public Dictionary<int, int> Ids { get; } = [];

        /// <summary>This adapter's thread ids → their numbers in the session (from 1; <see cref="ThreadId"/>).</summary>
        public Dictionary<int, int> ThreadNumbers { get; } = [];

        /// <summary>This adapter's thread ids by their number in the session, less 1.</summary>
        public List<int> Threads { get; } = [];

        public bool Stopped { get; set; }

        /// <summary>Another program's stop asked this one to pause (<see cref="BreakAllOnStop"/>), and it hasn't yet.</summary>
        public bool BreakPending { get; set; }

        /// <summary>The program that stopped went on before this one paused for it: it goes on as soon as it has.</summary>
        public bool ResumeOnBreak { get; set; }

        /// <summary>It is paused because another program stopped: it goes on when that one does.</summary>
        public bool Broken { get; set; }

        /// <summary>The thread of this adapter's last stop (its own id).</summary>
        public int StoppedThread { get; set; }

        /// <summary>It couldn't join the session (its launch failed), or its program ended: requests and events skip it.</summary>
        public bool Ended { get; set; }

        /// <summary>Its program's exit code (independent sessions).</summary>
        public int? ExitCode { get; set; }

        /// <summary>
        /// Its end has been reported (<see cref="PartChanged"/>), or it ended without a report: an end that finds it ended
        /// already waits for this, so <see cref="EndPartAsync"/> never returns before the report its program's own end
        /// raced it to (macOS CI, run 43597436045).
        /// </summary>
        public TaskCompletionSource EndReported { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>The adapter the session was launched with.</summary>
    public IDebugAdapter Primary { get; }

    public Capabilities Capabilities => Primary.Capabilities;

    public Task Initialized => Primary.Initialized;

    public Task Closed => _closed.Task;

    public event Func<DapEvent, Task>? EventReceived;

    public event EventHandler<string>? Log;

    /// <summary>
    /// A line of the debugger's own about one program (its adapter's log, a pause or continue that failed for it), once
    /// the session names its programs (<see cref="NamesPrograms"/>) and something reads this: the Debug Console shows it
    /// in that program's view, prefixed with its name only in the view of all programs (#648). Otherwise such a line goes
    /// to <see cref="Log"/>, starting with <c>[Program]</c>, a line of the session's own in every view, prefix and all
    /// (DebugSessionsTests on Windows CI, run 46835732387: "[Partner] Not paused with the other program" in Partner's view).
    /// </summary>
    public event EventHandler<CompoundProgramLog>? ProgramLog;

    /// <summary>The adapters in the session.</summary>
    public int PartCount => Parts().Count;

    /// <summary>The adapter of the program at <paramref name="index"/> while it's in the session (a web app's group, #547), or null.</summary>
    public IDebugAdapter? AdapterOf(int index)
    {
        lock (_gate)
        {
            return _parts.Find(p => p.Index == index && !p.Ended)?.Adapter;
        }
    }

    public IReadOnlyList<IDebugAdapter> Adapters => [.. Parts().SelectMany(p => p.Adapter.Adapters)];

    /// <summary>Each part's adapter (<see cref="IDebugAdapter.Describe"/>).</summary>
    public string Describe() => string.Join(" | ", Parts().Select(p => $"{p.Name}{(p.Starting ? " (starting)" : string.Empty)}: {p.Adapter.Describe()}"));

    public Task SettleAsync(TimeSpan wait) => Task.WhenAll(Parts().Select(p => p.Adapter.SettleAsync(wait)));

    private static DapJsonContext Json => DapJsonContext.Default;

    private void Attach(Part part)
    {
        Hook(part, part.Adapter, abandoned: null);
        lock (_gate)
        {
            _parts.Add(part);
        }
    }

    /// <summary>Passes <paramref name="adapter"/>'s events and log on as <paramref name="part"/>'s; its events stop once its start is <paramref name="abandoned"/>.</summary>
    private void Hook(Part part, IDebugAdapter adapter, StrongBox<bool>? abandoned)
    {
        adapter.EventReceived += e => abandoned is not null && Volatile.Read(ref abandoned.Value) ? Task.CompletedTask : OnEventAsync(part, e);
        adapter.Log += (_, line) => LogFor(part, line, prefixPrimary: false);
    }

    /// <summary>
    /// Logs <paramref name="line"/> as <paramref name="part"/>'s (<see cref="ProgramLog"/>), or on <see cref="Log"/> with
    /// its name before it, but the primary's own adapter log as it is unless <paramref name="prefixPrimary"/>.
    /// </summary>
    private void LogFor(Part part, string line, bool prefixPrimary = true)
    {
        if (NamesPrograms && ProgramLog is { } handler)
        {
            handler(this, new CompoundProgramLog(part.Name, line));
        }
        else
        {
            Log?.Invoke(this, part.Index == 0 && !prefixPrimary ? line : $"[{part.Name}] {line}");
        }
    }

    /// <summary>Ends <paramref name="part"/> when <paramref name="adapter"/> ends, unless its start was <paramref name="abandoned"/> by then.</summary>
    private void EndWith(Part part, IDebugAdapter adapter, StrongBox<bool> abandoned) =>
        _ = adapter.Closed.ContinueWith(_ => Volatile.Read(ref abandoned.Value) ? Task.CompletedTask : EndAsync(part), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();

    /// <summary>
    /// Adds <paramref name="adapter"/> to the running session: <paramref name="launch"/> starts its debuggee while the
    /// session's breakpoints and exception settings are replayed to it, then it is configured.
    /// </summary>
    public Task AddAsync(IDebugAdapter adapter, string name, Func<IDebugAdapter, Task> launch, CancellationToken cancellationToken, bool attached = false) =>
        AddAsync(name, _ => Task.FromResult(adapter), launch, static (_, _, _) => Task.FromResult(false), index: null, cancellationToken, attached);

    /// <summary>
    /// <paramref name="index"/> when it's free, or the lowest free index when it's null (with the gate held). Throws when
    /// the session is full or the index is taken.
    /// </summary>
    private int FreeIndex(int? index)
    {
        if (_parts.Count >= _slots)
        {
            throw new InvalidOperationException($"A debug session holds at most {_slots} adapters.");
        }

        if (index is { } wanted)
        {
            return _parts.Any(p => p.Index == wanted)
                ? throw new InvalidOperationException($"The debug session already has a program at index {wanted}.")
                : wanted;
        }

        var free = 1;
        while (_parts.Any(p => p.Index == free))
        {
            free++;
        }

        return free < _slots ? free : throw new InvalidOperationException($"A debug session holds at most {_slots} adapters.");
    }

    /// <summary>
    /// Adds a program to the running session (multiple startup projects, M14c): <paramref name="create"/> starts its
    /// adapter, which joins as with the other overload. When the start fails, <paramref name="startAgain"/> gets the
    /// adapter, the error and the attempt (from 1): it undoes the attempt (ends the adapter with its program) and says
    /// true to start again in the same place, under the same index, or says false to fail. An abandoned attempt's
    /// events and end are no longer the session's.
    /// </summary>
    /// <param name="index">
    /// The program's index in the session, which <see cref="PartChanged"/> reports: the caller's own number for it (its
    /// place in the caller's list of programs), from 1 (the primary's is 0), below <see cref="MaxParts"/> and not yet
    /// taken; null for the lowest free one. A caller that numbers its programs before their adapters start needs its
    /// own: programs added at once join in the order their adapters started, which needn't be the order they were
    /// added in, and a program whose adapter didn't start takes no index here.
    /// </param>
    /// <param name="attached">Its program is attached to: the session's Stop detaches from it (#547).</param>
    public async Task AddAsync(
        string name,
        Func<CancellationToken, Task<IDebugAdapter>> create,
        Func<IDebugAdapter, Task> launch,
        Func<IDebugAdapter, Exception, int, Task<bool>> startAgain,
        int? index,
        CancellationToken cancellationToken,
        bool attached = false)
    {
        if (index < 1 || index >= _slots)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"A program's index in a debug session is from 1 to {_slots - 1}.");
        }

        lock (_gate)
        {
            _ = FreeIndex(index);
        }

        var adapter = await create(cancellationToken).ConfigureAwait(false);
        Part part;
        try
        {
            lock (_gate)
            {
                part = new Part(adapter, name, FreeIndex(index)) { Starting = true, Attached = attached };
                _parts.Add(part);
            }
        }
        catch (InvalidOperationException)
        {
            await adapter.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        var abandoned = new StrongBox<bool>();
        Hook(part, adapter, abandoned);
        for (var attempt = 1; ; attempt++)
        {
            EndWith(part, adapter, abandoned);
            Exception failure;
            try
            {
                await JoinAsync(part, adapter, launch, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            // The attempt's events and end are no longer the session's, whether it starts again or fails.
            Volatile.Write(ref abandoned.Value, true);
            var again = await startAgain(adapter, failure, attempt).ConfigureAwait(false);
            var disposed = false;
            if (again)
            {
                MarkDisposed(part, adapter); // not again with the session, should the next start not come
                await adapter.DisposeAsync().ConfigureAwait(false);
                disposed = true;
                try
                {
                    adapter = await create(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    again = false;
                }
            }

            if (!again)
            {
                // The rest of the session goes on without it (an independent session ends if it was the last one).
                if (Independent)
                {
                    await EndAsync(part).ConfigureAwait(false);
                }
                else
                {
                    lock (_gate)
                    {
                        part.Ended = true;
                        Unqueue(part);
                    }

                    part.EndReported.TrySetResult();
                }

                if (!disposed)
                {
                    MarkDisposed(part, adapter);
                    await adapter.DisposeAsync().ConfigureAwait(false);
                }

                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
            }

            abandoned = new StrongBox<bool>();
            lock (_gate)
            {
                // A fresh start: what the abandoned attempt bound, stopped on or showed is gone.
                part.Adapter = adapter;
                part.Disposed = 0;
                part.Starting = true;
                part.Ids.Clear();
                part.ThreadNumbers.Clear();
                part.Threads.Clear();
                part.Stopped = false;
                part.StoppedThread = 0;
                Unqueue(part);
                if (_shown == part)
                {
                    _shown = null;
                }

                foreach (var states in _states.Values)
                {
                    states.Remove(part.Index);
                }
            }

            Hook(part, adapter, abandoned);
        }
    }

    /// <summary>One start of a joining program: its launch, the session's breakpoints and settings, its configuration.</summary>
    private async Task JoinAsync(Part part, IDebugAdapter adapter, Func<IDebugAdapter, Task> launch, CancellationToken cancellationToken)
    {
        var launching = launch(adapter);
        try
        {
            await Task.WhenAny(launching, adapter.Initialized.WaitAsync(cancellationToken)).ConfigureAwait(false);
            if (launching.IsFaulted || launching.IsCanceled)
            {
                await launching.ConfigureAwait(false);
            }

            await adapter.Initialized.WaitAsync(cancellationToken).ConfigureAwait(false);
            await ReplayAsync(part, cancellationToken).ConfigureAwait(false);
            await adapter.ConfigurationDoneAsync(cancellationToken).ConfigureAwait(false);

            // A program in the terminal or a console window is attached to only now (DebugService's held launch), and
            // that attach can wait a minute more for netcoredbg (DebugAdapter.AttachAsync): it joins once it's answered.
            await launching.ConfigureAwait(false);
            lock (_gate)
            {
                part.Starting = false;
            }
        }
        catch
        {
            // Some adapters answer the launch only after configurationDone: once the start failed, so may the launch.
            _ = launching.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            throw;
        }
    }

    private async Task ReplayAsync(Part part, CancellationToken cancellationToken)
    {
        List<(string Path, SourceBreakpoint[] Specs, int[] Ids)> files;
        FunctionBreakpoint[]? functions;
        (string[] Filters, ExceptionFilterOptions[]? Options)? exceptions;
        int[] functionIds;
        lock (_gate)
        {
            files = [.. _breakpoints.Select(b => (b.Key, b.Value.Specs, b.Value.Ids))];
            functions = _functions;
            functionIds = _functionIds;
            exceptions = _exceptions;
        }

        foreach (var (path, specs, ids) in files)
        {
            var states = await SendBreakpointsAsync(part, path, specs, ids, cancellationToken).ConfigureAwait(false);
            foreach (var state in states)
            {
                await RaiseAsync(DapEvents.Breakpoint, JsonSerializer.SerializeToElement(new BreakpointEvent("changed", state), Json.BreakpointEvent)).ConfigureAwait(false);
            }
        }

        if (functions is { Length: > 0 })
        {
            foreach (var state in await SendFunctionBreakpointsAsync(part, functions, functionIds, cancellationToken).ConfigureAwait(false))
            {
                await RaiseAsync(DapEvents.Breakpoint, JsonSerializer.SerializeToElement(new BreakpointEvent("changed", state), Json.BreakpointEvent)).ConfigureAwait(false);
            }
        }

        if (exceptions is { } settings)
        {
            await part.Adapter.SetExceptionBreakpointsAsync(settings.Filters, cancellationToken, settings.Options).ConfigureAwait(false);
        }
    }

    // ------------------------------------------------------------------ ids

    private int Id(int value, Part part) => value * _slots + part.Index;

    /// <summary>A variables reference: 0 (none) stays 0.</summary>
    private int Reference(int value, Part part) => value == 0 ? 0 : Id(value, part);

    /// <summary>
    /// The session's id of <paramref name="part"/>'s thread <paramref name="value"/>: its number in the part, not the
    /// thread's own id, which is the OS's (netcoredbg's, the Codalus debugger's). A macOS thread id is system-wide and
    /// rises with uptime (24 million after 13 days): times 64, or 256 in a web app's group nested in a session of
    /// programs, it passed an int, the stop's thread wrapped, and the session never stopped (#553's regression, ADR 0109).
    /// 0 (none, or every thread) stays the part's 0.
    /// </summary>
    private int ThreadId(int value, Part part)
    {
        if (value == 0)
        {
            return Id(0, part);
        }

        lock (_gate)
        {
            if (!part.ThreadNumbers.TryGetValue(value, out var number))
            {
                part.Threads.Add(value);
                number = part.Threads.Count;
                part.ThreadNumbers[value] = number;
            }

            return Id(number, part);
        }
    }

    /// <summary>The part a thread id of the session's (<see cref="ThreadId"/>) belongs to, and the thread's id in it.</summary>
    private (Part Part, int Thread) ThreadOwner(int id, string command)
    {
        lock (_gate)
        {
            var (part, number) = Owner(id, command);
            return number == 0 ? (part, 0)
                : number > 0 && number <= part.Threads.Count ? (part, part.Threads[number - 1])
                : throw new DapException(command, "That thread isn't in the debug session.");
        }
    }

    private (Part Part, int Value) Owner(int id, string command)
    {
        lock (_gate)
        {
            var index = id % _slots;
            return _parts.Find(p => p.Index == index) is { } part ? (part, id / _slots) : throw new DapException(command, "That debug target has ended.");
        }
    }

    /// <summary>The program's own id of <paramref name="threadId"/> (a nested web app's too), or the id itself once its program has ended.</summary>
    public int DisplayThreadId(int threadId)
    {
        try
        {
            var (part, thread) = ThreadOwner(threadId, "threads");
            return part.Adapter.DisplayThreadId(thread);
        }
        catch (DapException)
        {
            return threadId;
        }
    }

    /// <summary>The adapters still in the session.</summary>
    private List<Part> Parts()
    {
        lock (_gate)
        {
            return [.. _parts.Where(p => !p.Ended)];
        }
    }

    // ------------------------------------------------------------------ events

    private async Task OnEventAsync(Part part, DapEvent e)
    {
        if (part.Ended)
        {
            return;
        }

        switch (e.Name)
        {
            case DapEvents.Initialized:
                return;
            case DapEvents.Stopped when DebugAdapter.Read(e.Body, Json.StoppedEvent) is { } stopped:
                StoppedEvent? show = null;
                List<Part> others = [];
                var goOn = false;
                lock (_gate)
                {
                    // Paused for another program's stop (BreakAllOnStop): it waits with that stop, or, when that
                    // program went on or ended meanwhile, goes on too.
                    var forAnother = part.BreakPending && stopped.Reason == "pause";
                    part.BreakPending = false;
                    goOn = forAnother && (part.ResumeOnBreak || _shown is null);
                    part.ResumeOnBreak = false;
                    part.Broken = forAnother && !goOn;
                    part.Stopped = !goOn;
                    part.StoppedThread = stopped.ThreadId ?? 0;
                }

                if (goOn)
                {
                    await ContinueQuietlyAsync(part).ConfigureAwait(false);
                    return;
                }

                lock (_gate)
                {
                    var mapped = stopped with
                    {
                        ThreadId = stopped.ThreadId is { } thread ? ThreadId(thread, part) : null,
                        HitBreakpointIds = stopped.HitBreakpointIds?.Select(id => part.Ids.GetValueOrDefault(id)).Where(id => id != 0).ToArray(),
                    };
                    if (_shown is null || _shown == part)
                    {
                        _shown = part;
                        _shownReason = stopped.Reason;
                        show = mapped;
                        others = OthersToBreak(part, stopped.Reason);
                    }
                    else
                    {
                        _waiting.Enqueue((part, mapped));
                    }
                }

                if (show is not null)
                {
                    await RaiseAsync(e.Name, JsonSerializer.SerializeToElement(show, Json.StoppedEvent)).ConfigureAwait(false);
                }

                Break(others);
                return;
            case DapEvents.Continued when DebugAdapter.Read(e.Body, Json.ContinuedEvent) is { } continued:
                bool forward;
                lock (_gate)
                {
                    part.Stopped = false;
                    Unqueue(part);
                    forward = _shown == part;
                    if (forward)
                    {
                        _shown = null;
                    }
                }

                if (forward)
                {
                    await RaiseAsync(e.Name, JsonSerializer.SerializeToElement(continued with { ThreadId = ThreadId(continued.ThreadId, part) }, Json.ContinuedEvent)).ConfigureAwait(false);
                    ShowNext();
                }

                return;
            case DapEvents.Thread when DebugAdapter.Read(e.Body, Json.ThreadEvent) is { } thread:
                await RaiseAsync(e.Name, JsonSerializer.SerializeToElement(thread with { ThreadId = ThreadId(thread.ThreadId, part) }, Json.ThreadEvent)).ConfigureAwait(false);
                return;
            case DapEvents.Breakpoint when DebugAdapter.Read(e.Body, Json.BreakpointEvent) is { Breakpoint.Id: { } partId } changed:
                Breakpoint? merged;
                lock (_gate)
                {
                    if (!part.Ids.TryGetValue(partId, out var ours))
                    {
                        return; // one the adapter set itself
                    }

                    merged = Merge(ours, part, changed.Breakpoint);
                }

                await RaiseAsync(e.Name, JsonSerializer.SerializeToElement(changed with { Breakpoint = merged }, Json.BreakpointEvent)).ConfigureAwait(false);
                return;
            case DapEvents.Terminated:
                await EndAsync(part).ConfigureAwait(false);
                return;
            case DapEvents.Process when Independent && DebugAdapter.Read(e.Body, Json.ProcessEvent) is { SystemProcessId: { } pid }:
                PartChanged?.Invoke(this, new CompoundPartEvent(part.Name, part.Index, pid, Ended: false, ExitCode: null));
                if (part.Index == 0)
                {
                    await RaiseAsync(e.Name, e.Body).ConfigureAwait(false);
                }

                return;
            case DapEvents.Exited when Independent && DebugAdapter.Read(e.Body, Json.ExitedEvent) is { } exited:
                part.ExitCode = exited.ExitCode;
                if (part.Index == 0)
                {
                    await RaiseAsync(e.Name, e.Body).ConfigureAwait(false);
                }
                else
                {
                    var text = $"The program has exited with code {exited.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)} (0x{exited.ExitCode:x}).\n";
                    await RaiseAsync(DapEvents.Output, JsonSerializer.SerializeToElement(new OutputEvent(text, "console", Program: part.Name), Json.OutputEvent)).ConfigureAwait(false);
                }

                return;
            case DapEvents.Output when DebugAdapter.Read(e.Body, Json.OutputEvent) is { } output:
                // Each program's output carries its name once the session names its programs, as their threads do, for
                // the Debug Console's picker and prefixes (#648); a name an adapter sent itself isn't taken.
                var program = NamesPrograms ? part.Name : null;
                await RaiseAsync(
                        e.Name,
                        output.Program == program ? e.Body : JsonSerializer.SerializeToElement(output with { Program = program }, Json.OutputEvent))
                    .ConfigureAwait(false);
                return;
            case DapEvents.Exited or DapEvents.Process when part.Index != 0:
                // The browser's own process: the session's debuggee is the primary's.
                return;
            default:
                await RaiseAsync(e.Name, e.Body).ConfigureAwait(false);
                return;
        }
    }

    /// <summary>The session's state of breakpoint <paramref name="id"/> after <paramref name="part"/> reported <paramref name="state"/>: bound when any adapter bound it.</summary>
    private Breakpoint Merge(int id, Part part, Breakpoint state)
    {
        if (!_states.TryGetValue(id, out var states))
        {
            _states[id] = states = [];
        }

        states[part.Index] = state;
        var best = states.Values.FirstOrDefault(s => s.Verified) ?? states.GetValueOrDefault(0) ?? state;
        return best with { Id = id };
    }

    /// <summary>
    /// The programs to pause for <paramref name="part"/>'s stop (<see cref="BreakAllOnStop"/>), marked as asked: the
    /// running ones, but not for a pause (Break All pauses each itself). Under the lock.
    /// </summary>
    private List<Part> OthersToBreak(Part part, string? reason)
    {
        if (!BreakAllOnStop || !Independent || reason == "pause")
        {
            return [];
        }

        var others = _parts.Where(p => p != part && !p.Ended && !p.Stopped && !p.Starting && !p.BreakPending && p.Adapter.Capabilities.SupportsBreakWithOtherPrograms).ToList();
        foreach (var other in others)
        {
            other.BreakPending = true;
            other.ResumeOnBreak = false;
        }

        return others;
    }

    /// <summary>Pauses the programs <see cref="OthersToBreak"/> chose, off the event that stopped the first one.</summary>
    private void Break(List<Part> others)
    {
        foreach (var other in others)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    await other.Adapter.PauseAsync(0, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException or InvalidOperationException)
                {
                    // Its program is ending, or stopped by itself meanwhile: no pause comes.
                    lock (_gate)
                    {
                        other.BreakPending = false;
                        other.ResumeOnBreak = false;
                    }

                    LogFor(other, $"Not paused with the other program: {ex.Message}");
                }
            });
        }
    }

    /// <summary>A program paused for another's stop goes on with it (its stop never showed).</summary>
    private async Task ContinueQuietlyAsync(Part part)
    {
        try
        {
            await part.Adapter.ContinueAsync(part.StoppedThread, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            LogFor(part, $"Didn't go on with the other program: {ex.Message}");
        }
    }

    private void Unqueue(Part part)
    {
        var keep = _waiting.Where(w => w.Part != part).ToList();
        _waiting.Clear();
        foreach (var item in keep)
        {
            _waiting.Enqueue(item);
        }
    }

    /// <summary>Shows the next waiting stop, if none shows (off the caller's event, which may still hold the event lock).</summary>
    private void ShowNext()
    {
        StoppedEvent? next = null;
        List<Part> others = [];
        lock (_gate)
        {
            while (_shown is null && _waiting.TryDequeue(out var waiting))
            {
                if (waiting.Part.Stopped)
                {
                    _shown = waiting.Part;
                    _shownReason = waiting.Stop.Reason;
                    next = waiting.Stop;
                    waiting.Part.Broken = false;
                    others = OthersToBreak(waiting.Part, waiting.Stop.Reason);
                }
            }
        }

        if (next is not null)
        {
            _ = Task.Run(() => RaiseAsync(DapEvents.Stopped, JsonSerializer.SerializeToElement(next, Json.StoppedEvent)));
            Break(others);
        }
    }

    private async Task EndSessionAsync()
    {
        if (Interlocked.Exchange(ref _ending, 1) == 0)
        {
            await RaiseAsync(DapEvents.Terminated, default).ConfigureAwait(false);
        }

        _closed.TrySetResult();
    }

    /// <summary>
    /// Ends one program of an independent session (M63, a compose service restarted, stopped or detached alone): its
    /// adapter is disconnected, ending the program, and disposed; the other programs go on. The session ends with it
    /// only when it was the last one and no place is <see cref="Reserve"/>d. Nothing happens when it ended already.
    /// </summary>
    /// <param name="terminateDebuggee">False detaches from the program, which goes on (the Processes window's Detach Process, #547).</param>
    public async Task EndPartAsync(int index, CancellationToken cancellationToken, bool terminateDebuggee = true)
    {
        if (!Independent)
        {
            throw new InvalidOperationException("Only a session of independent programs ends one of them alone.");
        }

        Part? part;
        lock (_gate)
        {
            part = _parts.Find(p => p.Index == index && !p.Ended);
        }

        if (part is null)
        {
            return;
        }

        var adapter = part.Adapter;
        try
        {
            await adapter.DisconnectAsync(terminateDebuggee, cancellationToken).WaitAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException or TimeoutException or OperationCanceledException)
        {
            // Ended all the same below. A cancellation is the session's end: the last program's end ends the session,
            // whose token the caller may have given (Terminate Process on the last program, #547; Linux smoke, run
            // 45670700961).
        }

        // Its end through Closed (EndWith) and this one are the same: whichever comes first ends it.
        await EndAsync(part).ConfigureAwait(false);
        await DisposePartAsync(part).ConfigureAwait(false);
    }

    /// <summary>
    /// <paramref name="adapter"/>, disposed by its failed start, is <paramref name="part"/>'s: the session doesn't dispose
    /// it again (a second dispose of a program's adapter never returned, and the session never ended: DebugStartAgainTests).
    /// </summary>
    private void MarkDisposed(Part part, IDebugAdapter adapter)
    {
        lock (_gate)
        {
            if (ReferenceEquals(part.Adapter, adapter))
            {
                part.Disposed = 1;
            }
        }
    }

    /// <summary>Disposes <paramref name="part"/>'s adapter, once.</summary>
    private static async Task DisposePartAsync(Part part)
    {
        if (Interlocked.Exchange(ref part.Disposed, 1) == 0)
        {
            await part.Adapter.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// One adapter ended: the others are disconnected (terminating their debuggees), then the session ends once. In an
    /// independent session the others go on, and the session ends with the last one.
    /// </summary>
    private async Task EndAsync(Part part)
    {
        if (Independent)
        {
            bool last;
            bool already;
            lock (_gate)
            {
                already = part.Ended;
                if (!already)
                {
                    part.Ended = true;
                    part.Stopped = false;
                    Unqueue(part);
                    if (_shown == part)
                    {
                        _shown = null;
                    }
                }

                last = _parts.All(p => p.Ended) && Volatile.Read(ref _reserved) <= 0;
            }

            if (already)
            {
                // Another end of it (its program's, or EndPartAsync's) reports it: returns once it has.
                await part.EndReported.Task.ConfigureAwait(false);
                return;
            }

            try
            {
                PartChanged?.Invoke(this, new CompoundPartEvent(part.Name, part.Index, null, Ended: true, part.ExitCode));
            }
            finally
            {
                part.EndReported.TrySetResult();
            }

            if (!last)
            {
                ShowNext();
                return;
            }

            await EndSessionAsync().ConfigureAwait(false);
            return;
        }

        if (part.Ended || Interlocked.Exchange(ref _ending, 1) == 1)
        {
            return;
        }

        foreach (var other in Parts().Where(p => p != part).Reverse())
        {
            try
            {
                await other.Adapter.DisconnectAsync(terminateDebuggee: true, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DapException or DapConnectionLostException or TimeoutException or IOException or ObjectDisposedException)
            {
            }
        }

        await RaiseAsync(DapEvents.Terminated, default).ConfigureAwait(false);
        _closed.TrySetResult();
    }

    private async Task RaiseAsync(string name, JsonElement body)
    {
        if (EventReceived is not { } handler)
        {
            return;
        }

        // Events of several adapters reach the session one at a time, in each adapter's order.
        await _raising.WaitAsync().ConfigureAwait(false);
        try
        {
            await handler(new DapEvent(name, body)).ConfigureAwait(false);
        }
        finally
        {
            _raising.Release();
        }
    }

    // ------------------------------------------------------------------ requests

    public Task ConfigurationDoneAsync(CancellationToken cancellationToken) => Primary.ConfigurationDoneAsync(cancellationToken);

    public async Task<Breakpoint[]> SetBreakpointsAsync(string path, SourceBreakpoint[] breakpoints, CancellationToken cancellationToken)
    {
        int[] ids;
        List<Part> parts;
        lock (_gate)
        {
            if (_breakpoints.TryGetValue(path, out var previous))
            {
                // The file's previous breakpoints are replaced: forget their ids.
                foreach (var stale in previous.Ids)
                {
                    _states.Remove(stale);
                }

                foreach (var part in _parts)
                {
                    foreach (var key in part.Ids.Where(p => previous.Ids.Contains(p.Value)).Select(p => p.Key).ToList())
                    {
                        part.Ids.Remove(key);
                    }
                }
            }

            ids = [.. breakpoints.Select(_ => ++_nextId)];
            _breakpoints[path] = (breakpoints, ids);
            parts = [.. _parts.Where(p => !p.Ended)];
        }

        Breakpoint[] result = [];
        foreach (var part in parts)
        {
            result = await SendBreakpointsAsync(part, path, breakpoints, ids, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Sends a file's breakpoints to one adapter; returns the session's merged states.</summary>
    private async Task<Breakpoint[]> SendBreakpointsAsync(Part part, string path, SourceBreakpoint[] specs, int[] ids, CancellationToken cancellationToken)
    {
        Breakpoint[] response;
        string? excluded;
        lock (_gate)
        {
            excluded = _excluded.GetValueOrDefault((part.Index, path));
        }

        try
        {
            if (excluded is not null)
            {
                // The adapter keeps none in the file; they show why, unless another adapter binds them.
                await part.Adapter.SetBreakpointsAsync(path, [], cancellationToken).ConfigureAwait(false);
                response = [.. specs.Select(_ => new Breakpoint(Verified: false, Message: excluded))];
            }
            else
            {
                response = await part.Adapter.SetBreakpointsAsync(path, specs, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (DapException ex) when (part.Index != 0)
        {
            response = [.. specs.Select(_ => new Breakpoint(Verified: false, Message: ex.Message))];
        }

        var result = new Breakpoint[ids.Length];
        lock (_gate)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                var state = i < response.Length ? response[i] : new Breakpoint(Verified: false);
                if (state.Id is { } partId)
                {
                    part.Ids[partId] = ids[i];
                }

                result[i] = Merge(ids[i], part, state);
            }
        }

        return result;
    }

    /// <summary>
    /// The function breakpoints, with the session's ids as a file's breakpoints have (#547): an adapter binds one later,
    /// as the module with its method loads, and its event names the adapter's id, which the session maps to its own.
    /// Without that map the event was dropped as one the adapter set itself, and a function breakpoint that bound once
    /// the program ran stayed unverified in a session of programs (DebuggerDepthTests, once F5 was one).
    /// </summary>
    public async Task<Breakpoint[]> SetFunctionBreakpointsAsync(FunctionBreakpoint[] breakpoints, CancellationToken cancellationToken)
    {
        int[] ids;
        List<Part> parts;
        lock (_gate)
        {
            foreach (var stale in _functionIds)
            {
                _states.Remove(stale);
            }

            foreach (var part in _parts)
            {
                foreach (var key in part.Ids.Where(p => _functionIds.Contains(p.Value)).Select(p => p.Key).ToList())
                {
                    part.Ids.Remove(key);
                }
            }

            _functions = breakpoints;
            _functionIds = ids = [.. breakpoints.Select(_ => ++_nextId)];
            parts = [.. _parts.Where(p => !p.Ended)];
        }

        Breakpoint[] result = [];
        foreach (var part in parts)
        {
            result = await SendFunctionBreakpointsAsync(part, breakpoints, ids, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Sends the function breakpoints to one adapter; returns the session's merged states.</summary>
    private async Task<Breakpoint[]> SendFunctionBreakpointsAsync(Part part, FunctionBreakpoint[] breakpoints, int[] ids, CancellationToken cancellationToken)
    {
        Breakpoint[] response;
        try
        {
            response = await part.Adapter.SetFunctionBreakpointsAsync(breakpoints, cancellationToken).ConfigureAwait(false);
        }
        catch (DapException ex) when (part.Index != 0)
        {
            response = [.. breakpoints.Select(_ => new Breakpoint(Verified: false, Message: ex.Message))];
        }

        var result = new Breakpoint[ids.Length];
        lock (_gate)
        {
            for (var i = 0; i < ids.Length; i++)
            {
                var state = i < response.Length ? response[i] : new Breakpoint(Verified: false);
                if (state.Id is { } partId)
                {
                    part.Ids[partId] = ids[i];
                }

                result[i] = Merge(ids[i], part, state);
            }
        }

        return result;
    }

    public async Task SetExceptionBreakpointsAsync(string[] filters, CancellationToken cancellationToken, ExceptionFilterOptions[]? options = null)
    {
        lock (_gate)
        {
            _exceptions = (filters, options);
        }

        foreach (var part in Parts())
        {
            await part.Adapter.SetExceptionBreakpointsAsync(filters, cancellationToken, options).ConfigureAwait(false);
        }
    }

    public Task ContinueAsync(int threadId, CancellationToken cancellationToken) =>
        ResumeAsync(threadId, "continue", (adapter, thread) => adapter.ContinueAsync(thread, cancellationToken), cancellationToken);

    public Task NextAsync(int threadId, CancellationToken cancellationToken) =>
        ResumeAsync(threadId, "next", (adapter, thread) => adapter.NextAsync(thread, cancellationToken), cancellationToken);

    public Task StepInAsync(int threadId, CancellationToken cancellationToken) =>
        ResumeAsync(threadId, "stepIn", (adapter, thread) => adapter.StepInAsync(thread, cancellationToken), cancellationToken);

    public Task StepOutAsync(int threadId, CancellationToken cancellationToken) =>
        ResumeAsync(threadId, "stepOut", (adapter, thread) => adapter.StepOutAsync(thread, cancellationToken), cancellationToken);

    public bool AppliesBreakpointBehaviors(int threadId) => ThreadOwner(threadId, "stopped") is var (part, thread) && part.Adapter.AppliesBreakpointBehaviors(thread);

    public Capabilities CapabilitiesOf(int threadId) => ThreadOwner(threadId, "capabilities") is var (part, thread) ? part.Adapter.CapabilitiesOf(thread) : Capabilities;

    public async Task<StepInTarget[]> StepInTargetsAsync(int frameId, CancellationToken cancellationToken)
    {
        var (part, frame) = Owner(frameId, "stepInTargets");
        return [.. (await part.Adapter.StepInTargetsAsync(frame, cancellationToken).ConfigureAwait(false)).Select(t => t with { Id = Id(t.Id, part) })];
    }

    public Task StepInAsync(int threadId, int targetId, CancellationToken cancellationToken) =>
        ResumeAsync(threadId, "stepIn", (adapter, thread) => adapter.StepInAsync(thread, targetId / _slots, cancellationToken), cancellationToken);

    public async Task<GotoTarget[]> GotoTargetsAsync(int threadId, string path, int line, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "gotoTargets");
        return [.. (await part.Adapter.GotoTargetsAsync(thread, path, line, cancellationToken).ConfigureAwait(false)).Select(t => t with { Id = Id(t.Id, part) })];
    }

    public Task GotoAsync(int threadId, int targetId, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "goto");
        return part.Adapter.GotoAsync(thread, targetId / _slots, cancellationToken);
    }

    public Task<ReadMemoryResponse> ReadMemoryAsync(int threadId, string memoryReference, long offset, int count, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "readMemory");
        return part.Adapter.ReadMemoryAsync(thread, memoryReference, offset, count, cancellationToken);
    }

    public Task<int> WriteMemoryAsync(int threadId, string memoryReference, long offset, byte[] data, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "writeMemory");
        return part.Adapter.WriteMemoryAsync(thread, memoryReference, offset, data, cancellationToken);
    }

    public Task<DisassembledInstruction[]> DisassembleAsync(int threadId, string memoryReference, int instructionOffset, int count, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "disassemble");
        return part.Adapter.DisassembleAsync(thread, memoryReference, instructionOffset, count, cancellationToken);
    }

    public async Task<bool> LoadSymbolsAsync(string moduleId, CancellationToken cancellationToken)
    {
        // A module's id names it in its own adapter: the one that has it takes the request.
        DapException? refused = null;
        foreach (var part in Parts())
        {
            try
            {
                if (await part.Adapter.LoadSymbolsAsync(moduleId, cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }
            }
            catch (DapException ex)
            {
                refused ??= ex;
            }
        }

        return refused is null ? false : throw refused;
    }

    public Task<RegisterValue[]> RegistersAsync(int frameId, CancellationToken cancellationToken)
    {
        var (part, frame) = Owner(frameId, "codalus/registers");
        return part.Adapter.RegistersAsync(frame, cancellationToken);
    }

    public Task StepInstructionAsync(int threadId, bool into, CancellationToken cancellationToken) =>
        ResumeAsync(threadId, into ? "stepIn" : "next", (adapter, thread) => adapter.StepInstructionAsync(thread, into, cancellationToken), cancellationToken);

    public Task<string> MakeObjectIdAsync(string expression, int? frameId, CancellationToken cancellationToken)
    {
        var (part, frame) = Owner(frameId ?? 0, "codalus/makeObjectId");
        return part.Adapter.MakeObjectIdAsync(expression, frameId is null ? null : frame, cancellationToken);
    }

    public Task DeleteObjectIdAsync(string name, int? frameId, CancellationToken cancellationToken)
    {
        var (part, frame) = Owner(frameId ?? 0, "codalus/deleteObjectId");
        return part.Adapter.DeleteObjectIdAsync(name, frameId is null ? null : frame, cancellationToken);
    }

    public Task FreezeThreadAsync(int threadId, bool frozen, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "codalus/freezeThread");
        return part.Adapter.FreezeThreadAsync(thread, frozen, cancellationToken);
    }

    private async Task ResumeAsync(int threadId, string command, Func<IDebugAdapter, int, Task> resume, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, command);
        List<Part> paused = [];
        lock (_gate)
        {
            if (BreakAllOnStop && Independent)
            {
                // Every program goes on with this one, for a step too (they pause again at its end): the ones paused
                // for a stop or by Break All, and the one whose stop shows when this isn't it. A program waiting to
                // show a stop of its own stays, and shows it next.
                paused = [.. _parts.Where(p => p != part && !p.Ended && p.Stopped && (p.Broken || p == _shown || _waiting.Any(w => w.Part == p && w.Stop.Reason == "pause")))];
                foreach (var other in _parts.Where(p => p != part && p.BreakPending))
                {
                    other.ResumeOnBreak = true;
                }
            }
            else if (command == "continue" && _shown == part && _shownReason == "pause")
            {
                // Continue after Pause: every adapter the pause stopped goes on.
                paused = [.. _waiting.Where(w => w.Stop.Reason == "pause").Select(w => w.Part).Distinct()];
            }

            foreach (var other in paused)
            {
                Unqueue(other);
                other.Stopped = false;
                other.Broken = false;
                if (_shown == other)
                {
                    _shown = null;
                }
            }

            Unqueue(part);
            part.Stopped = false;
            part.Broken = false;
            if (_shown == part)
            {
                _shown = null;
            }
        }

        await resume(part.Adapter, thread).ConfigureAwait(false);
        foreach (var other in paused)
        {
            try
            {
                await other.Adapter.ContinueAsync(other.StoppedThread, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (Independent && ex is DapException or DapConnectionLostException)
            {
                LogFor(other, $"Continue failed: {ex.Message}"); // its program ended meanwhile
            }
        }

        ShowNext();
    }

    /// <summary>
    /// Pauses <paramref name="threadId"/>'s adapter, or with 0 every running adapter. A program still joining is left
    /// out, as by <see cref="ThreadsAsync"/>: netcoredbg can't pause it until it has attached, and its Break All waits
    /// for that (<see cref="DebugAdapter.PauseAsync"/>, up to a minute), which would hold up the next programs' pauses
    /// and stop it once attached, after the session may have gone on.
    /// </summary>
    public async Task PauseAsync(int threadId, CancellationToken cancellationToken)
    {
        if (threadId != 0)
        {
            var (part, thread) = ThreadOwner(threadId, "pause");
            await part.Adapter.PauseAsync(thread, cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (var part in Parts().Where(p => !p.Stopped))
        {
            if (part.Starting)
            {
                LogFor(part, "Not paused: it's still starting.");
                continue;
            }

            try
            {
                await part.Adapter.PauseAsync(0, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DapException or DapConnectionLostException)
            {
                // Its program is ending, or its adapter ended meanwhile: the others still pause.
                LogFor(part, $"Pause failed: {ex.Message}");
            }
        }
    }

    public async Task<DapThread[]> ThreadsAsync(CancellationToken cancellationToken)
    {
        var result = new List<DapThread>();
        var named = NamesPrograms;
        foreach (var part in Parts())
        {
            if (part.Starting && !part.Stopped)
            {
                // A program still joining has no threads to list yet, and netcoredbg answers only after
                // configurationDone or a later attach (up to its 5 or 15 seconds): another program's stop would wait for it.
                continue;
            }

            try
            {
                foreach (var thread in await part.Adapter.ThreadsAsync(cancellationToken).ConfigureAwait(false))
                {
                    result.Add(new DapThread(ThreadId(thread.Id, part), named || (part.Index != 0 && !Independent) ? $"{part.Name}: {thread.Name}" : thread.Name, thread.Frozen));
                }
            }
            catch (DapException) when (part.Index != 0 || Independent)
            {
                // Not attached yet, or its program is ending.
            }
            catch (DapConnectionLostException) when (Independent)
            {
                // Its program ended meanwhile.
            }
        }

        return [.. result];
    }

    public async Task<StackTraceResponse> StackTraceAsync(int threadId, int levels, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "stackTrace");
        var response = await part.Adapter.StackTraceAsync(thread, levels, cancellationToken).ConfigureAwait(false);
        return response with { StackFrames = [.. response.StackFrames.Select(f => f with { Id = Id(f.Id, part) })] };
    }

    public async Task<Scope[]> ScopesAsync(int frameId, CancellationToken cancellationToken)
    {
        var (part, frame) = Owner(frameId, "scopes");
        return [.. (await part.Adapter.ScopesAsync(frame, cancellationToken).ConfigureAwait(false)).Select(s => s with { VariablesReference = Reference(s.VariablesReference, part) })];
    }

    public async Task<Variable[]> VariablesAsync(int variablesReference, CancellationToken cancellationToken)
    {
        var (part, reference) = Owner(variablesReference, "variables");
        return [.. (await part.Adapter.VariablesAsync(reference, cancellationToken).ConfigureAwait(false)).Select(v => v with { VariablesReference = Reference(v.VariablesReference, part) })];
    }

    public async Task<Variable[]> VariablesAsync(int variablesReference, VariablesPage page, CancellationToken cancellationToken)
    {
        var (part, reference) = Owner(variablesReference, "variables");
        return [.. (await part.Adapter.VariablesAsync(reference, page, cancellationToken).ConfigureAwait(false)).Select(v => v with { VariablesReference = Reference(v.VariablesReference, part) })];
    }

    public async Task<EvaluateResponse> EvaluateAsync(string expression, int? frameId, string context, CancellationToken cancellationToken)
    {
        Part part;
        int? frame = null;
        if (frameId is { } id)
        {
            (part, var value) = Owner(id, "evaluate");
            frame = value;
        }
        else
        {
            lock (_gate)
            {
                part = _shown ?? _parts[0];
            }
        }

        var response = await part.Adapter.EvaluateAsync(expression, frame, context, cancellationToken).ConfigureAwait(false);
        return response with { VariablesReference = Reference(response.VariablesReference, part) };
    }

    public async Task<SetVariableResponse> SetVariableAsync(int variablesReference, string name, string value, CancellationToken cancellationToken)
    {
        var (part, reference) = Owner(variablesReference, "setVariable");
        var response = await part.Adapter.SetVariableAsync(reference, name, value, cancellationToken).ConfigureAwait(false);
        return response with { VariablesReference = response.VariablesReference is { } r ? Reference(r, part) : null };
    }

    public async Task<SetExpressionResponse> SetExpressionAsync(string expression, string value, int? frameId, CancellationToken cancellationToken)
    {
        var part = Parts()[0];
        int? frame = null;
        if (frameId is { } id)
        {
            (part, var partFrame) = Owner(id, "setExpression");
            frame = partFrame;
        }

        var response = await part.Adapter.SetExpressionAsync(expression, value, frame, cancellationToken).ConfigureAwait(false);
        return response with { VariablesReference = response.VariablesReference is { } r ? Reference(r, part) : null };
    }

    public Task<ExceptionInfoResponse> ExceptionInfoAsync(int threadId, CancellationToken cancellationToken)
    {
        var (part, thread) = ThreadOwner(threadId, "exceptionInfo");
        return part.Adapter.ExceptionInfoAsync(thread, cancellationToken);
    }

    /// <summary>
    /// Keeps <paramref name="path"/>'s breakpoints out of adapter <paramref name="part"/> from its next
    /// <see cref="SetBreakpointsAsync"/> on: it gets none in the file, and a breakpoint no other adapter binds carries
    /// <paramref name="reason"/> (#75: the server runs the code it started with, so its lines no longer match the file).
    /// The caller sends the file's breakpoints again for it to apply.
    /// </summary>
    public void ExcludeFromPart(int part, string path, string reason)
    {
        lock (_gate)
        {
            _excluded[(part, path)] = reason;
        }
    }

    /// <summary>The files kept out of adapter <paramref name="part"/> (<see cref="ExcludeFromPart"/>).</summary>
    public IReadOnlyList<string> ExcludedFrom(int part)
    {
        lock (_gate)
        {
            return [.. _excluded.Keys.Where(k => k.Part == part).Select(k => k.Path)];
        }
    }

    /// <summary>Adapter <paramref name="part"/> gets every file's breakpoints again from its next <see cref="SetBreakpointsAsync"/> on.</summary>
    public void ClearExclusions(int part)
    {
        lock (_gate)
        {
            foreach (var key in _excluded.Keys.Where(k => k.Part == part).ToList())
            {
                _excluded.Remove(key);
            }
        }
    }

    /// <summary>
    /// Detaches the primary, leaving its program running, and ends the others (the browser closes): a Blazor Web App's
    /// server that <c>dotnet watch</c> runs is about to be restarted by it (#75). The session then ends.
    /// The primary goes first, and its adapter ends at once: netcoredbg keeps the server's PDBs open until its process
    /// ends, and on Windows <c>dotnet watch</c>'s rebuild can't replace a locked one. Ended after the browser (whose end
    /// can take its 15 seconds), it outlived the rebuild's ten retries of the copy (Windows CI, run 40863024322).
    /// </summary>
    public async Task DetachPrimaryAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _ending, 1) == 1)
        {
            return; // the session ends already (the server exited, or Stop): nothing is left to detach from
        }

        Volatile.Write(ref _detaching, 1); // the session ends once the others did, not with the primary
        var watch = System.Diagnostics.Stopwatch.StartNew();
        TimeSpan disconnected = default, disposed = default;
        try
        {
            try
            {
                await Primary.DisconnectAsync(terminateDebuggee: false, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException)
            {
            }

            disconnected = watch.Elapsed;
            lock (_gate)
            {
                _parts[0].Ended = true; // disposed here, not again with the session
            }

            _parts[0].EndReported.TrySetResult();

            await DisposePartAsync(_parts[0]).ConfigureAwait(false);
            disposed = watch.Elapsed;
            foreach (var part in Parts().Where(p => p.Index != 0).Reverse())
            {
                try
                {
                    await part.Adapter.DisconnectAsync(terminateDebuggee: true, cancellationToken).WaitAsync(TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException or TimeoutException)
                {
                }
            }
        }
        finally
        {
            // A detach that waited (a server dotnet watch restarts, 7 to 8 s on macOS, never ending on its CI runner,
            // run 40920415026): which step it waited in.
            if (watch.Elapsed > TimeSpan.FromSeconds(2))
            {
                Log?.Invoke(this, $"Detaching from the server took {Seconds(watch.Elapsed)} s: the disconnect {Seconds(disconnected)} s, the adapter's end {Seconds(disposed - disconnected)} s, the other programs' {Seconds(watch.Elapsed - disposed)} s.");
            }

            _closed.TrySetResult();
        }
    }

    private static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Breakpoint exclusions by adapter and file (paths compared as the session's breakpoints are).</summary>
    private sealed class ExclusionComparer : IEqualityComparer<(int Part, string Path)>
    {
        public static readonly ExclusionComparer Instance = new();

        public bool Equals((int Part, string Path) x, (int Part, string Path) y) => x.Part == y.Part && StringComparer.OrdinalIgnoreCase.Equals(x.Path, y.Path);

        public int GetHashCode((int Part, string Path) obj) => HashCode.Combine(obj.Part, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Path));
    }

    /// <summary>Ends every adapter: the joined ones first (the browser closes), then the primary.</summary>
    public async Task DisconnectAsync(bool terminateDebuggee, CancellationToken cancellationToken)
    {
        Interlocked.Exchange(ref _ending, 1);
        foreach (var part in Parts().AsEnumerable().Reverse())
        {
            try
            {
                await part.Adapter.DisconnectAsync(terminateDebuggee && !part.Attached, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException)
            {
            }
        }
    }

    /// <summary>Whether every program still in the session was attached to (a session of attaches: Stop detaches from them all).</summary>
    public bool AllAttached => Parts().All(p => p.Attached);

    public async ValueTask DisposeAsync()
    {
        // Every program's adapter, those that ended before the session too: a program ends as its adapter closes (Stop's
        // disconnect), and an adapter whose process outlives its session, js-debug's DAP server, stayed running once a
        // page was one program of a session (#547; the web join test's leftover node process).
        List<Part> parts;
        lock (_gate)
        {
            parts = [.. _parts];
        }

        foreach (var part in parts.AsEnumerable().Reverse())
        {
            await DisposePartAsync(part).ConfigureAwait(false);
        }

        // _raising stays: the session's end is raised under it, and the session disposes this adapter on that end, on
        // another thread, while the raise may still release it (seen when a startup project failed after the others
        // ended). It has no wait handle to free.
        _closed.TrySetResult();
    }
}

/// <summary>A program of an independent compound session (M14c): started with <see cref="ProcessId"/>, or ended with <see cref="ExitCode"/>.</summary>
public sealed record CompoundPartEvent(string Name, int Index, int? ProcessId, bool Ended, int? ExitCode);

/// <summary>A line of the debugger's own about the program named <paramref name="Program"/> (<see cref="CompoundDebugAdapter.ProgramLog"/>).</summary>
public sealed record CompoundProgramLog(string Program, string Line);
