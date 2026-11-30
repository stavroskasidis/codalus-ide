using System.Diagnostics;
using System.Text.Json;
using Codalus.Platform;
using Codalus.Rpc;

namespace Codalus.Debugging;

/// <summary>
/// Finds netcoredbg (ADR 0007): <c>CODALUS_NETCOREDBG</c>, then <c>debugger/netcoredbg</c> next to the shell, then
/// <c>.work/netcoredbg</c> in a source checkout (where <c>eng/get-netcoredbg.sh</c> puts it).
/// </summary>
public static class DebugAdapterLocator
{
    public const string EnvironmentVariable = "CODALUS_NETCOREDBG";

    public static string? Resolve()
    {
        var exe = OperatingSystem.IsWindows() ? "netcoredbg.exe" : "netcoredbg";
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable(EnvironmentVariable) is { Length: > 0 } fromEnv)
        {
            candidates.Add(Directory.Exists(fromEnv) ? Path.Combine(fromEnv, exe) : fromEnv);
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "debugger", exe));
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Codalus.slnx")))
            {
                candidates.Add(Path.Combine(directory.FullName, ".work", "netcoredbg", exe));
                break;
            }
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>
    /// Whether <paramref name="program"/> runs as x64 on this Arm64 Mac: a Mach-O executable for x86-64 only (the x64
    /// <c>dotnet</c>, or the apphost of .NET 5 and earlier). Such a process needs the x64 debugger (M33, ADR 0030).
    /// </summary>
    public static bool RunsAsX64OnArm64Mac(string program)
    {
        if (!OperatingSystem.IsMacOS() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.Arm64)
        {
            return false;
        }

        try
        {
            Span<byte> header = stackalloc byte[8];
            using var file = File.OpenRead(program);
            return file.Read(header) == 8 && IsMachOX64(header);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>A thin 64-bit Mach-O header (<c>MH_MAGIC_64</c>, little-endian) whose CPU type is x86-64.</summary>
    public static bool IsMachOX64(ReadOnlySpan<byte> header) =>
        header.Length >= 8
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header) == 0xFEEDFACF
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) == 0x01000007;

    /// <summary>Points at the x64 netcoredbg (a folder or the executable), on an Arm64 machine.</summary>
    public const string X64EnvironmentVariable = "CODALUS_NETCOREDBG_X64";

    /// <summary>
    /// The x64 netcoredbg for programs that run as x64 on an Arm64 machine (M33, ADR 0030: .NET Core 2.x to .NET 5 on
    /// Apple silicon): <c>CODALUS_NETCOREDBG_X64</c>, then <c>debugger/x64/</c> next to the shell, then
    /// <c>.work/netcoredbg-x64</c> in a source checkout (<c>eng/get-netcoredbg.sh --x64</c>). On an x64 machine it is the
    /// regular one.
    /// </summary>
    public static string? ResolveX64()
    {
        if (System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.Arm64)
        {
            return Resolve();
        }

        var exe = OperatingSystem.IsWindows() ? "netcoredbg.exe" : "netcoredbg";
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable(X64EnvironmentVariable) is { Length: > 0 } fromEnv)
        {
            candidates.Add(Directory.Exists(fromEnv) ? Path.Combine(fromEnv, exe) : fromEnv);
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "debugger", "x64", exe));
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Codalus.slnx")))
            {
                candidates.Add(Path.Combine(directory.FullName, ".work", "netcoredbg-x64", exe));
                break;
            }
        }

        return candidates.FirstOrDefault(File.Exists);
    }
}

/// <summary>
/// One debug adapter process (netcoredbg <c>--interpreter=vscode</c>) and its DAP connection, with typed requests.
/// The adapter's stderr goes to <see cref="Log"/>.
/// </summary>
public sealed partial class DebugAdapter : IDebugAdapter
{
    /// <summary>How long <see cref="DisconnectAsync"/> waits for the adapter's answer.</summary>
    private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(10);

    private readonly IHostProcess _process;
    private readonly DapConnection _connection;
    private readonly TaskCompletionSource _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private DebugAdapter(IHostProcess process, bool translatesLineFeeds = false)
    {
        _process = process;
        _connection = new DapConnection(translatesLineFeeds ? new LineFeedRestoringStream(process.Output) : process.Output, process.Input);
        _connection.EventReceived += OnEventAsync;
        _connection.HandlerFailed += (_, ex) => Log?.Invoke(this, "Event handler failed: " + ex);
        process.ErrorLine += line =>
        {
            lock (_stderr)
            {
                if (_stderr.Length < 4096)
                {
                    _stderr.AppendLine(line);
                }

                _stderrTail.Enqueue(line);
                if (_stderrTail.Count > 20)
                {
                    _stderrTail.Dequeue();
                }
            }

            Log?.Invoke(this, line);
        };

        // The connection normally closes when the adapter's output ends with it. On Unix the debuggee inherits that
        // output, so an adapter that exits before its debuggee would leave the session running forever (M33).
        _ = process.Exited.ContinueWith(_ => AbandonUnlessClosedAsync(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    private async Task AbandonUnlessClosedAsync()
    {
        await _connection.Closed.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!_connection.Closed.IsCompleted && !_connection.OutputEnded)
        {
            Log?.Invoke(this, $"The debug adapter exited (code {ExitCode()}), and a process it started still holds its output.");
            _connection.Abandon();
        }
    }

    /// <summary>
    /// The adapter process's exit code, or "unknown". On Unix .NET reports a process a signal ended as 128 plus the
    /// signal, so that is named too: "139, signal 11".
    /// </summary>
    private string ExitCode()
    {
        if (_process.Exited is not { IsCompletedSuccessfully: true, Result: { } code })
        {
            return "unknown";
        }

        var text = code.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return !OperatingSystem.IsWindows() && code is > 128 and < 128 + 65 ? text + ", signal " + (code - 128).ToString(System.Globalization.CultureInfo.InvariantCulture) : text;
    }

    /// <summary>
    /// The Codalus debugger's host ended right after a program's end without sending <c>exited</c>, and without its log
    /// saying why: no unhandled exception and no "[adapter] ends" (Linux CI, PR #561's run 45872761291). So a session
    /// whose connection closed waits a moment for the process to finish ending, and <see cref="Describe"/> says how it
    /// ended and what it wrote to stderr.
    /// </summary>
    public async Task SettleAsync(TimeSpan wait) =>
        await ((Task)_process.Exited).WaitAsync(wait).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>The adapter's last lines of stderr, where a crash says what happened (<see cref="_stderr"/> keeps the first ones).</summary>
    private readonly Queue<string> _stderrTail = new();

    /// <summary>The last lines the adapter wrote to stderr (up to 1,000 characters), or null.</summary>
    private string? StderrTail()
    {
        string text;
        lock (_stderr)
        {
            text = string.Join(" / ", _stderrTail.Where(l => !string.IsNullOrWhiteSpace(l))).Trim();
        }

        return text.Length == 0 ? null : text.Length > 1000 ? "…" + text[^1000..] : text;
    }

    /// <summary>The start of the adapter's stderr, to say why a pipe transport failed.</summary>
    private readonly System.Text.StringBuilder _stderr = new();

    /// <summary>The adapter process's exit code once it has exited (tests tell a clean end from a crash by it).</summary>
    internal Task<int?> AdapterExited => _process.Exited;

    public Capabilities Capabilities { get; private set; } = new();

    /// <summary>
    /// Completes on the adapter's <c>initialized</c> event: breakpoints can be sent, then <c>configurationDone</c>.
    /// (netcoredbg sends it right after <c>initialize</c>, before anyone could subscribe to events.)
    /// </summary>
    public Task Initialized => _initialized.Task;

    /// <summary>Adapter events, in order (see <see cref="DapConnection.EventReceived"/>).</summary>
    public event Func<DapEvent, Task>? EventReceived;

    public event EventHandler<string>? Log;

    /// <summary>Completes when the adapter exits or closes its output.</summary>
    public Task Closed => _connection.Closed;

    public DapConnection Connection => _connection;

    /// <summary>The Codalus debugger (<c>codalus-debughost --clr-dap</c>, M54), which answers <c>codalus/applyChanges</c> (M55).</summary>
    public bool IsCodalus { get; private init; }

    /// <summary>Starts the adapter at <paramref name="path"/> and sends <c>initialize</c>.</summary>
    /// <param name="environment">Added to the adapter's own environment (M33: what netcoredbg needs on Linux).</param>
    public static Task<DebugAdapter> StartAsync(string path, CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? environment = null) =>
        StartAsync(DebugAdapterStartInfo.Local(path) with { Environment = environment }, cancellationToken);

    /// <summary>
    /// Starts the adapter as <paramref name="info"/> says (netcoredbg here, or through a pipe transport on another
    /// machine, M14c) and sends <c>initialize</c>. With <paramref name="terminal"/>, the client offers DAP's
    /// <c>runInTerminal</c> and answers it through the terminal.
    /// </summary>
    /// <param name="compiler">Answers the Codalus debugger's <c>codalus/compileExpression</c> (M58): the expressions its evaluator doesn't read.</param>
    public static async Task<DebugAdapter> StartAsync(DebugAdapterStartInfo info, CancellationToken cancellationToken, ITerminalLauncher? terminal = null, Func<CompileExpressionArguments, CancellationToken, Task<CompileExpressionResponse>>? compiler = null)
    {
        var launch = new ProcessLaunchInfo(info.Program, info.Arguments)
        {
            Environment = info.Environment,
            WorkingDirectory = info.Launcher is not null ? info.WorkingDirectory
                : info.WorkingDirectory ?? (Path.IsPathRooted(info.Program) ? Path.GetDirectoryName(info.Program)! : Environment.CurrentDirectory),
        };
        var process = await (info.Launcher ?? LocalProcessLauncher.Instance).StartAsync(launch, cancellationToken).ConfigureAwait(false);
        var adapter = new DebugAdapter(process, info.TranslatesLineFeeds)
        {
            Transport = info.Transport,
            _local = info.Transport is null && info.Launcher is null or LocalProcessLauncher,
            IsCodalus = info.IsCodalus || info.Arguments.Contains(CoreClrAdapter.AdapterArgument),
        };
        if (terminal is not null)
        {
            adapter._connection.Handle("runInTerminal", (arguments, ct) => RunInTerminalAsync(terminal, arguments, ct));
        }

        if (compiler is not null)
        {
            adapter._connection.Handle(CompileExpressionCommand, async (arguments, ct) =>
            {
                var request = Read(arguments, DapJsonContext.Default.CompileExpressionArguments) ?? throw new InvalidOperationException("codalus/compileExpression: no arguments.");
                return JsonSerializer.SerializeToElement(await compiler(request, ct).ConfigureAwait(false), DapJsonContext.Default.CompileExpressionResponse);
            });
        }

        process.BeginErrorRead();
        adapter._connection.Start();
        try
        {
            adapter.Capabilities = await adapter._connection.RequestAsync(
                "initialize",
                new InitializeArguments("codalus", "Codalus IDE", "coreclr", SupportsVariablePaging: true, SupportsRunInTerminalRequest: terminal is not null, SupportsExpressionCompiler: compiler is not null),
                DapJsonContext.Default.InitializeArguments,
                DapJsonContext.Default.Capabilities,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (info.Transport is not null && ex is DapConnectionLostException)
        {
            // A transport that ended before the adapter answered (ssh refused, the container is gone…): say what it printed.
            var stderr = adapter._stderr.ToString().Trim();
            await adapter.DisposeAsync().ConfigureAwait(false);
            throw new InvalidOperationException($"The debugger didn't start through {info.Transport}{(stderr.Length == 0 ? "." : ": " + stderr)}", ex);
        }
        catch
        {
            await adapter.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return adapter;
    }

    /// <summary>The pipe transport's name (<c>ssh host</c>, a container, a WSL distribution), or null when local.</summary>
    public string? Transport { get; private init; }

    /// <summary>Answers <c>runInTerminal</c>: starts the program in a terminal and returns its process id.</summary>
    public static async Task<JsonElement> RunInTerminalAsync(ITerminalLauncher terminal, JsonElement arguments, CancellationToken cancellationToken)
    {
        var request = Read(arguments, DapJsonContext.Default.RunInTerminalRequestArguments)
                      ?? throw new InvalidOperationException("runInTerminal: no arguments.");
        if (request.Args.Length == 0)
        {
            throw new InvalidOperationException("runInTerminal: no program to run.");
        }

        var launch = new TerminalLaunch(
            request.Title ?? Path.GetFileNameWithoutExtension(request.Args[0]),
            request.Args[0],
            request.Args[1..],
            request.Cwd,
            new Dictionary<string, string?>(request.Env ?? [], StringComparer.Ordinal));
        var processId = await terminal.LaunchAsync(launch, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.SerializeToElement(new RunInTerminalResponse(processId), DapJsonContext.Default.RunInTerminalResponse);
    }

    private static DapJsonContext Json => DapJsonContext.Default;

    public Task LaunchAsync(LaunchArguments arguments, CancellationToken cancellationToken)
    {
        _program = arguments.Program;
        _programTemp = arguments.Env?.GetValueOrDefault("TMPDIR");
        return _connection.RequestAsync("launch", arguments, Json.LaunchArguments, cancellationToken);
    }

    /// <summary>Launches with arguments of another shape (a remote target's program and paths, M14c).</summary>
    public Task LaunchAsync<T>(T arguments, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info, CancellationToken cancellationToken) =>
        _connection.RequestAsync("launch", arguments, info, cancellationToken);

    /// <summary>
    /// Attaches to process <see cref="AttachArguments.ProcessId"/>. netcoredbg attaches on whichever of <c>attach</c> and
    /// <c>configurationDone</c> comes last, and waits its fixed 5 seconds for the runtime there. A program started in the
    /// terminal or a console window is attached to once it reaches the startup hook, usually after
    /// <c>configurationDone</c> (netcoredbg sends <c>initialized</c> with its answer to <c>initialize</c>), and then it's
    /// this request that netcoredbg fails when the runtime reports late, or answers with its command timeout when the
    /// attach runs past its 15 seconds (<see cref="IsStartupTimeout"/>; PR #35's Windows CI): as after
    /// <see cref="ConfigurationDoneAsync"/>, a program that still runs gets <see cref="LateRuntimeWait"/> more, and
    /// netcoredbg debugs it once its runtime reports.
    /// </summary>
    public async Task AttachAsync(AttachArguments arguments, CancellationToken cancellationToken)
    {
        _attachedTo = arguments.ProcessId;
        try
        {
            await _connection.RequestAsync("attach", arguments, Json.AttachArguments, cancellationToken).ConfigureAwait(false);
        }
        catch (DapException ex) when (IsStartupTimeout(ex) && !cancellationToken.IsCancellationRequested && RunningProgram() is { } program)
        {
            using (program)
            {
                await WaitForRuntimeAsync(program, ex, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Attaches with arguments of another shape (the desktop-CLR adapter's, M43b).</summary>
    public Task AttachAsync<T>(T arguments, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info, CancellationToken cancellationToken) =>
        _connection.RequestAsync("attach", arguments, info, cancellationToken);

    /// <summary>
    /// Ends the configuration: netcoredbg starts the program (or attaches) and waits a fixed 5 seconds for its runtime
    /// (<see cref="IsStartupTimeout"/>). Past them, or past the 15 seconds after which netcoredbg answers any request
    /// with its command timeout, a program on this machine that still runs gets <see cref="LateRuntimeWait"/> more:
    /// netcoredbg gives up waiting, not the start, and debugs the program once its runtime reports. Throws the timeout
    /// when the program ended first (or isn't found), or when netcoredbg can't take up a runtime that started (a
    /// launched program is ended: <see cref="StuckRuntimeWait"/>), so that the start is made again; and
    /// <see cref="InvalidOperationException"/> when the longer wait runs out too (a launched program is ended).
    /// </summary>
    public async Task ConfigurationDoneAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _connection.RequestAsync("configurationDone", new EmptyArguments(), Json.EmptyArguments, cancellationToken).ConfigureAwait(false);
        }
        catch (DapException ex) when (IsStartupTimeout(ex) && !cancellationToken.IsCancellationRequested && RunningProgram() is { } program)
        {
            using (program)
            {
                await WaitForRuntimeAsync(program, ex, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// netcoredbg's answer when the program's runtime didn't report to it within 5 seconds of the launch or attach (its
    /// fixed <c>startupWaitTimeout</c>, which no option or variable changes; E_FAIL), to the request that started it: the
    /// later of the launch or attach and <c>configurationDone</c>. That's <c>configurationDone</c>, except for an attach
    /// sent after it (a program started in the terminal, <see cref="AttachAsync(AttachArguments, CancellationToken)"/>);
    /// a launch never comes after it.
    /// <para>
    /// Also netcoredbg's command timeout (<see cref="CommandTimeoutMessage"/>) to that request, when the start itself
    /// runs past its fixed 15 seconds (PR #97's Windows CI: the packaged WinUI app attached to on a loaded runner). On
    /// Windows ICorDebug's attach waits without a limit for the process's loader breakpoint, then netcoredbg waits its 5
    /// seconds for the CreateProcess callback. netcoredbg goes on starting after that answer (its worker finishes a
    /// request before it takes the next), so the program is waited for as after the 5 seconds; ending the session at
    /// the answer detached from a program that netcoredbg was about to debug. When this answer still ends the start (the
    /// program ended first, or netcoredbg runs on another machine, where nothing waits for it), the start is made again
    /// only on this machine (<c>DebugService.IsStartupTimeout</c>): on another, the program netcoredbg is still starting
    /// would be left behind.
    /// </para>
    /// TODO(issue): ask Samsung/netcoredbg for a configurable wait.
    /// The Codalus debugger's start timeout is <see cref="IsClrStartTimeout"/>.
    /// </summary>
    public static bool IsStartupTimeout(Exception ex) =>
        ex is DapException { Command: "configurationDone" or "attach" }
        && (ex.Message.Contains("0x80004005", StringComparison.OrdinalIgnoreCase) || IsCommandTimeout(ex));

    /// <summary>
    /// The Codalus debugger's answer to a launch that ran past one of its start limits (<see cref="CoreClrAdapter.StartTimeoutCode"/>):
    /// it ended the program, so the start can be made again. A program's first start after its build is the slow one
    /// (on macOS its first launch is scanned; on a loaded machine everything is slow), and the next one is quick.
    /// </summary>
    public static bool IsClrStartTimeout(Exception ex) =>
        ex is DapException { Command: "launch", Code: CoreClrAdapter.StartTimeoutCode };

    /// <summary>
    /// How long a start waits, past netcoredbg's 5 seconds (or its 15-second command timeout), for the runtime of a
    /// program on this machine (<see cref="ConfigurationDoneAsync"/>); and how long Break All waits for netcoredbg to
    /// have the process (<see cref="ThreadsOnceAttachedAsync"/>).
    /// </summary>
    internal TimeSpan LateRuntimeWait { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// How long, during <see cref="LateRuntimeWait"/>, a launched program's runtime may have been started (its debugger
    /// transport is there) without netcoredbg taking it up, before the start is given up so that it is made again
    /// (<see cref="WaitForRuntimeAsync"/>). Taking a runtime up takes netcoredbg a few seconds even on a loaded machine.
    /// </summary>
    internal TimeSpan StuckRuntimeWait { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The adapter's process, the program's (on Linux its state, T or t when stopped, and whether its runtime's debugger
    /// transport is there) and the connection's (<see cref="DapConnection.Describe"/>): whether a start that never stops
    /// waits on netcoredbg, on the program's runtime, or on an event that didn't come.
    /// </summary>
    public string Describe()
    {
        var adapter = _process.Id is { } id
            ? $"netcoredbg {id.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
              + (_process.Exited.IsCompleted ? $" (exited, code {ExitCode()}{(StderrTail() is { } stderr ? "; its stderr: " + stderr : string.Empty)})" : ThreadWaits(id) is { } adapterWaits ? $" ({adapterWaits})" : string.Empty)
            : "netcoredbg on another machine";
        string program;
        using (var running = RunningProgram())
        {
            program = running is null ? "no program running"
                : $"program {running.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                  + (ProcStat(running.Id) is { } stat ? $" in state {stat.State}, {(HasRuntimeTransport(running, _programTemp) ? "its runtime's debugger transport there" : "no runtime debugger transport")}" : string.Empty)
                  + (ThreadWaits(running.Id) is { } waits ? $" ({waits})" : string.Empty);
        }

        return $"{adapter}; {program}; {_connection.Describe()}";
    }

    /// <summary>
    /// Where a Linux process's threads wait in the kernel, from <c>/proc/&lt;pid&gt;/task/*/wchan</c>, grouped with the
    /// threads' distinct names: "9 threads: futex_wait_queue ×7 (Debuggee, .NET SigHandler, …), fifo_open ×1 (.NET Debugger)".
    /// Elsewhere, or when the process is gone, null. A launched program attached to netcoredbg that never loaded a
    /// module, in state S and with no stop (Linux arm64's debug.compound, run 41374588224, and debug.depth, run
    /// 40241261003), said nothing of what its runtime or netcoredbg waited on; a FIFO open (the transport's race,
    /// <see cref="WaitForRuntimeAsync"/>), a futex or a pipe read tells them apart.
    /// </summary>
    internal static string? ThreadWaits(int processId)
    {
        if (!OperatingSystem.IsLinux())
        {
            return null;
        }

        var tasks = $"/proc/{processId.ToString(System.Globalization.CultureInfo.InvariantCulture)}/task";
        string[] threads;
        try
        {
            threads = Directory.GetDirectories(tasks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        static string Read(string path)
        {
            try
            {
                return File.ReadAllText(path).Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        var groups = threads
            .Select(t => (Wait: Read(Path.Combine(t, "wchan")) is { Length: > 0 } w && w != "0" ? w : "running", Name: Read(Path.Combine(t, "comm"))))
            .GroupBy(t => t.Wait, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g =>
            {
                var names = g.Select(t => t.Name).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal).ToList();
                return $"{g.Key} \u00d7{g.Count().ToString(System.Globalization.CultureInfo.InvariantCulture)}"
                       + (names.Count > 0 ? $" ({string.Join(", ", names)})" : string.Empty);
            });
        return $"{threads.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)} threads: {string.Join(", ", groups)}";
    }

    /// <summary>
    /// The program netcoredbg attached to, or started (its child: dbgshim creates the process), while it runs; null for
    /// an adapter on another machine.
    /// </summary>
    private Process? RunningProgram()
    {
        if (!_local)
        {
            return null;
        }

        var id = _attachedTo ?? (_process.Id is { } adapter && Codalus.Platform.ProcessTree.Children(adapter) is [var child, ..] ? child : null);
        if (id is null)
        {
            return null;
        }

        try
        {
            var program = Process.GetProcessById(id.Value);
            if (!HasExited(program))
            {
                return program;
            }

            program.Dispose();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Gone.
        }

        return null;
    }

    /// <summary>
    /// Waits past netcoredbg's 5 seconds (or its command timeout: <see cref="IsStartupTimeout"/>) for the program's
    /// runtime (its first thread or module), while the program runs. netcoredbg's wait ends only its own waiting:
    /// dbgshim's registration for the runtime's start stays (on Windows its thread waits for the runtime's startup event
    /// without a limit), and once the runtime reports, netcoredbg attaches, binds the breakpoints and stops at them. It
    /// only leaves out the <c>process</c> event, which is raised here (after a command timeout netcoredbg may still raise
    /// its own: a second one changes nothing). Meanwhile netcoredbg is sent a request now and then
    /// (<see cref="WakeCommand"/>), which it doesn't know and answers at once: on macOS it can't take the runtime up
    /// without one.
    /// </summary>
    /// <remarks>
    /// macOS (PR #24's CI, and the probe runs 39031376883 and 39034047801 on macOS 26.6 with netcoredbg 3.2.0): a
    /// runtime that reports late finds dbgshim's registration and netcoredbg's debugger connects, but its CreateProcess
    /// callback blocks in <c>Interop::Init</c>, where netcoredbg hosts its own CoreCLR: <c>coreclr_initialize</c>, then
    /// <c>FILEInitStdHandles</c>, then <c>fileno(stdin)</c>, which on macOS takes stdin's lock (<c>flockfile</c>; glibc's
    /// doesn't). netcoredbg's main thread holds that lock while it waits to read DAP from stdin (<c>getc</c>, blocked in
    /// <c>read</c>). Within the 5 seconds it isn't reading: <c>configurationDone</c> is one of the commands it waits on
    /// before reading the next one. Once that has failed, it reads again, and the program stays held in its runtime's
    /// startup with no event ever reported. A request makes that read return and the lock go, and the callback goes on.
    /// TODO(issue): report upstream (Samsung/netcoredbg).
    /// <para>
    /// Linux (PR #32's CI; on a loaded Linux machine about one start in a thousand): a launched program whose
    /// runtime started can be one netcoredbg never takes up, because the .NET 11 runtime's debugger transport can
    /// deadlock at its start. The runtime creates its two FIFOs (<c>clr-debug-pipe-&lt;pid&gt;-&lt;key&gt;-in</c> and
    /// <c>-out</c> in the temp folder) in <c>DbgTransportSession::Init</c>, tells dbgshim it started, and its transport
    /// thread, once it runs, throws that channel away (its destructor unlinks both names) and makes new FIFOs under
    /// the same names to wait on. When the transport thread runs late (a loaded machine) and netcoredbg connects in
    /// between, netcoredbg opens the first <c>-in</c> FIFO, whose name is gone, and the runtime waits on the second:
    /// both block in <c>open</c> forever, the program held in its startup (delaying the runtime's <c>unlink</c> with
    /// <c>strace -e inject=unlink:delay_enter=1000000</c> makes every start do it). netcoredbg's attach gives up
    /// meanwhile (its startup callback's thread is gone) and nothing takes the runtime up after that, so once the program's transport has been there for
    /// <see cref="StuckRuntimeWait"/> without the runtime reported, a launched program is ended and the timeout thrown:
    /// the start is made again (DebugService). TODO(issue): report upstream (dotnet/runtime).
    /// </para>
    /// <para>
    /// netcoredbg doesn't reap a program that ends before its runtime reported: on Linux it stays a zombie, which
    /// <see cref="Process.HasExited"/> reads as running (<see cref="HasExited"/> reads its state).
    /// </para>
    /// </remarks>
    private async Task WaitForRuntimeAsync(Process program, DapException timeout, CancellationToken cancellationToken)
    {
        var waited = Stopwatch.StartNew();
        TimeSpan? transportSince = null;
        using var wakes = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var nextWake = TimeSpan.Zero;

        // netcoredbg gave up on one of two waits: its 5 seconds for the runtime, or its 15 seconds for the request.
        var commandTimeout = IsCommandTimeout(timeout);
        var more = LateRuntimeWait.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        Log?.Invoke(this, commandTimeout
            ? $"The debugger took longer than its 15 seconds to {(_attachedTo is null ? "start" : "attach to")} the program; waiting for its runtime (up to {more} seconds more)."
            : $"The debugger didn't see the program's runtime start within its 5 seconds; waiting for it (up to {more} seconds more).");
        var processEvent = _attachedTo is null
            ? new DapEvent(DapEvents.Process, JsonSerializer.SerializeToElement(new ProcessEvent(_program ?? program.ProcessName, program.Id, IsLocalProcess: true, StartMethod: "launch"), Json.ProcessEvent))
            : null;
        Volatile.Write(ref _lateProcess, processEvent);
        try
        {
            while (!_runtime.Task.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_connection.Closed.IsCompleted)
                {
                    // Ended meanwhile (the session was stopped): not a start to make again.
                    throw new DapConnectionLostException("The debug adapter ended while waiting for the program's runtime.", timeout);
                }

                if (HasExited(program))
                {
                    // Its runtime may have started first: the debugger says so in events, which are handled one by one
                    // and can wait behind others while this loop already sees the process gone. A short-lived program
                    // was then taken for one that never started, and started again (it ran twice). So the debugger is
                    // asked something first: by its answer everything it wrote before is read, and then handled.
                    await SettleEventsAsync(cancellationToken).ConfigureAwait(false);
                    if (_runtime.Task.IsCompleted)
                    {
                        break;
                    }

                    Log?.Invoke(this, $"The program ended {Seconds(waited)} seconds later, before its runtime started.");
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(timeout);
                }

                if (_attachedTo is null && transportSince is null && HasRuntimeTransport(program, _programTemp))
                {
                    transportSince = waited.Elapsed;
                }

                if (transportSince is { } since && waited.Elapsed - since >= StuckRuntimeWait)
                {
                    Log?.Invoke(this, $"The program's runtime started, but the debugger hasn't taken it up in {(waited.Elapsed - since).TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} seconds (its connection to the runtime is stuck); ending the program.");
                    KillProgram(program);
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(timeout);
                }

                if (waited.Elapsed >= LateRuntimeWait)
                {
                    // Where it stands, before the program is ended: stopped (T), its transport there or not, and what its
                    // threads and netcoredbg's wait on. A launch on Linux CI (run 41579219667) got E_FAIL from
                    // configurationDone and then a program that ran the whole minute without its runtime's transport.
                    Log?.Invoke(this, $"Still no runtime after {Seconds(waited)} seconds: {Describe()}");
                    if (_attachedTo is null)
                    {
                        KillProgram(program);
                    }

                    throw new InvalidOperationException(
                        $"The debugger didn't see the program's runtime start within {(LateRuntimeWait.TotalSeconds + (commandTimeout ? 15 : 5)).ToString("0", System.Globalization.CultureInfo.InvariantCulture)} seconds{(_attachedTo is null ? ", and ended the program" : string.Empty)}. Is it a .NET program?",
                        timeout);
                }

                if (waited.Elapsed >= nextWake)
                {
                    nextWake = waited.Elapsed + WakeInterval;
                    _ = _connection.RequestAsync(WakeCommand, new EmptyArguments(), Json.EmptyArguments, wakes.Token)
                        .ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                }

                await Task.WhenAny(_runtime.Task, _connection.Closed, Task.Delay(100, cancellationToken)).ConfigureAwait(false);
            }
        }
        catch
        {
            // The start failed: a runtime that reports now is no longer this start's.
            Volatile.Write(ref _lateProcess, null);
            throw;
        }
        finally
        {
            // The answers to the wake requests still on their way are nobody's.
            await wakes.CancelAsync().ConfigureAwait(false);
        }

        Log?.Invoke(this, $"The debugger saw the program's runtime start {Seconds(waited)} seconds later.");
        if (processEvent is not null && Interlocked.Exchange(ref _lateProcessRaised, 1) == 0)
        {
            // Its first thread or module came before the wait began: the process event follows them, before the start
            // goes on.
            _connection.Post(processEvent);
            await Task.WhenAny(_lateProcessPosted.Task, _connection.Closed, Task.Delay(Timeout.Infinite, cancellationToken)).ConfigureAwait(false);
        }
    }

    /// <summary>How long <see cref="SettleEventsAsync"/> waits for the debugger's answer and for its events to be handled.</summary>
    private static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Waits until the events the debugger wrote so far are handled: a request it answers at once
    /// (<see cref="WakeCommand"/>), then the events read before that answer. Bounded, and ended by the connection's end:
    /// a debugger that doesn't answer leaves things as they were.
    /// </summary>
    private async Task SettleEventsAsync(CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(SettleLimit);
        try
        {
            await _connection.RequestAsync(WakeCommand, new EmptyArguments(), Json.EmptyArguments, limit.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or ObjectDisposedException)
        {
            // netcoredbg doesn't know the request: its answer, an error, is what was waited for.
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return;
        }

        await Task.WhenAny(_connection.EventsHandledAsync(), _connection.Closed, Task.Delay(SettleLimit, cancellationToken)).ConfigureAwait(false);
    }

    private async Task OnEventAsync(DapEvent e)
    {
        if (e.Name == DapEvents.Initialized)
        {
            _initialized.TrySetResult();
        }
        else if (e.Name is DapEvents.Thread or DapEvents.Module or DapEvents.Stopped)
        {
            // netcoredbg reports threads and modules once it saw the program's runtime. One it saw late goes without
            // a process event: it is raised before them, and before the start goes on (WaitForRuntimeAsync).
            if (Volatile.Read(ref _lateProcess) is { } process && Interlocked.Exchange(ref _lateProcessRaised, 1) == 0)
            {
                await RaiseAsync(process).ConfigureAwait(false);
            }

            _runtime.TrySetResult();
        }

        await RaiseAsync(e).ConfigureAwait(false);
        if (ReferenceEquals(e, Volatile.Read(ref _lateProcess)))
        {
            _lateProcessPosted.TrySetResult();
        }
    }

    private Task RaiseAsync(DapEvent e) => EventReceived?.Invoke(e) ?? Task.CompletedTask;

    /// <summary>The <c>process</c> event of a launched program whose runtime netcoredbg is late to see, raised once.</summary>
    private DapEvent? _lateProcess;

    private int _lateProcessRaised;

    private readonly TaskCompletionSource _lateProcessPosted = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// A request no adapter knows (netcoredbg answers it with E_NOTIMPL and changes nothing), sent while waiting for a
    /// late runtime: reading it releases netcoredbg's stdin, which its CreateProcess callback waits for on macOS
    /// (<see cref="WaitForRuntimeAsync"/>).
    /// </summary>
    internal const string WakeCommand = "codalus/wake";

    /// <summary>How often <see cref="WakeCommand"/> is sent while waiting for a late runtime.</summary>
    private static readonly TimeSpan WakeInterval = TimeSpan.FromMilliseconds(250);

    private static string Seconds(Stopwatch watch) => watch.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Whether the program ended. On Linux a program netcoredbg started and never reaped (one whose runtime it didn't
    /// see) stays a zombie, which <see cref="Process.HasExited"/> reads as running.
    /// </summary>
    private static bool HasExited(Process program)
    {
        try
        {
            return program.HasExited || (OperatingSystem.IsLinux() && ProcStat(program.Id) is not { State: not ('Z' or 'X') });
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return true;
        }
    }

    private static void KillProgram(Process program)
    {
        try
        {
            ProcessTree.Kill(program);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // It ended meanwhile.
        }
    }

    /// <summary>
    /// Whether the program's runtime started its debugger transport (Linux): the FIFO it waits on for a debugger,
    /// <c>clr-debug-pipe-&lt;pid&gt;-&lt;start time&gt;-in</c> in its temp folder (the runtime's
    /// <c>PAL_GetTransportPipeName</c>: <c>TMPDIR</c>, else <c>/tmp</c>). Elsewhere, false.
    /// TODO(issue): macOS (the start time is in seconds there, and the same race is in its .NET 11 runtime).
    /// </summary>
    private static bool HasRuntimeTransport(Process program, string? programTemp)
    {
        if (!OperatingSystem.IsLinux() || ProcStat(program.Id) is not { } stat)
        {
            return false;
        }

        var temp = programTemp ?? Environment.GetEnvironmentVariable("TMPDIR");
        var name = $"clr-debug-pipe-{program.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)}-{stat.StartTime.ToString(System.Globalization.CultureInfo.InvariantCulture)}-in";
        return File.Exists(Path.Combine(string.IsNullOrEmpty(temp) ? "/tmp" : temp, name));
    }

    /// <summary>A Linux process's state and start time (clock ticks since boot), from <c>/proc/&lt;pid&gt;/stat</c>; null when it is gone.</summary>
    private static (char State, ulong StartTime)? ProcStat(int processId)
    {
        string stat;
        try
        {
            stat = File.ReadAllText($"/proc/{processId.ToString(System.Globalization.CultureInfo.InvariantCulture)}/stat");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        // pid (comm) state ppid …: the name can hold spaces and parentheses, so the fields are counted after the last
        // ')'. The state is the 3rd field, the start time the 22nd.
        var fields = stat[(stat.LastIndexOf(')') + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length > 19 && fields[0].Length == 1 && ulong.TryParse(fields[19], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var start)
            ? (fields[0][0], start)
            : null;
    }

    private readonly TaskCompletionSource _runtime = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Whether the adapter runs on this machine, so the program it starts is here too.</summary>
    private bool _local;

    private int? _attachedTo;

    private string? _program;

    /// <summary>The launched program's <c>TMPDIR</c>, when the launch sets one (<see cref="HasRuntimeTransport"/>).</summary>
    private string? _programTemp;

    public async Task<Breakpoint[]> SetBreakpointsAsync(string path, SourceBreakpoint[] breakpoints, CancellationToken cancellationToken)
    {
        if (!Capabilities.AppliesBreakpointBehaviors)
        {
            // netcoredbg: it stops at every hit, and the session applies hit counts, messages, filters and dependencies.
            breakpoints = [.. breakpoints.Select(b => b.WithoutBehaviors())];
        }

        return (await _connection.RequestAsync("setBreakpoints", new SetBreakpointsArguments(new Source(Path.GetFileName(path), path), breakpoints), Json.SetBreakpointsArguments, Json.SetBreakpointsResponse, cancellationToken).ConfigureAwait(false)).Breakpoints;
    }

    public async Task<Breakpoint[]> SetFunctionBreakpointsAsync(FunctionBreakpoint[] breakpoints, CancellationToken cancellationToken)
    {
        if (!Capabilities.SupportsHitConditionalBreakpoints)
        {
            breakpoints = [.. breakpoints.Select(b => b.HitCondition is null ? b : b with { HitCondition = null })];
        }

        return (await _connection.RequestAsync("setFunctionBreakpoints", new SetFunctionBreakpointsArguments(breakpoints), Json.SetFunctionBreakpointsArguments, Json.SetBreakpointsResponse, cancellationToken).ConfigureAwait(false)).Breakpoints;
    }

    public async Task<StepInTarget[]> StepInTargetsAsync(int frameId, CancellationToken cancellationToken) =>
        Capabilities.SupportsStepInTargetsRequest
            ? (await _connection.RequestAsync("stepInTargets", new StepInTargetsArguments(frameId), Json.StepInTargetsArguments, Json.StepInTargetsResponse, cancellationToken).ConfigureAwait(false)).Targets
            : [];

    public Task StepInAsync(int threadId, int targetId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("stepIn", new StepInArguments(threadId, targetId), Json.StepInArguments, cancellationToken);

    public async Task<GotoTarget[]> GotoTargetsAsync(int threadId, string path, int line, CancellationToken cancellationToken) =>
        Capabilities.SupportsGotoTargetsRequest
            ? (await _connection.RequestAsync("gotoTargets", new GotoTargetsArguments(new Source(Path.GetFileName(path), path), line), Json.GotoTargetsArguments, Json.GotoTargetsResponse, cancellationToken).ConfigureAwait(false)).Targets
            : [];

    public Task GotoAsync(int threadId, int targetId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("goto", new GotoArguments(threadId, targetId), Json.GotoArguments, cancellationToken);

    public Task<ReadMemoryResponse> ReadMemoryAsync(int threadId, string memoryReference, long offset, int count, CancellationToken cancellationToken) =>
        Capabilities.SupportsReadMemoryRequest
            ? _connection.RequestAsync("readMemory", new ReadMemoryArguments(memoryReference, count, offset), Json.ReadMemoryArguments, Json.ReadMemoryResponse, cancellationToken)
            : throw new DapException("readMemory", "This debugger doesn't read the program's memory.");

    public async Task<int> WriteMemoryAsync(int threadId, string memoryReference, long offset, byte[] data, CancellationToken cancellationToken) =>
        Capabilities.SupportsWriteMemoryRequest
            ? (await _connection.RequestAsync("writeMemory", new WriteMemoryArguments(memoryReference, Convert.ToBase64String(data), offset), Json.WriteMemoryArguments, Json.WriteMemoryResponse, cancellationToken).ConfigureAwait(false)).BytesWritten ?? data.Length
            : throw new DapException("writeMemory", "This debugger doesn't write the program's memory.");

    public async Task<DisassembledInstruction[]> DisassembleAsync(int threadId, string memoryReference, int instructionOffset, int count, CancellationToken cancellationToken) =>
        Capabilities.SupportsDisassembleRequest
            ? (await _connection.RequestAsync("disassemble", new DisassembleArguments(memoryReference, count, InstructionOffset: instructionOffset), Json.DisassembleArguments, Json.DisassembleResponse, cancellationToken).ConfigureAwait(false)).Instructions
            : throw new DapException("disassemble", "This debugger doesn't show machine code.");

    public async Task<bool> LoadSymbolsAsync(string moduleId, CancellationToken cancellationToken)
    {
        if (!Capabilities.SupportsSymbolLoading)
        {
            return false;
        }

        await _connection.RequestAsync("codalus/loadSymbols", new LoadSymbolsArguments(moduleId), Json.LoadSymbolsArguments, cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<RegisterValue[]> RegistersAsync(int frameId, CancellationToken cancellationToken) =>
        Capabilities.SupportsRegisters
            ? (await _connection.RequestAsync("codalus/registers", new RegistersArguments(frameId), Json.RegistersArguments, Json.RegistersResponse, cancellationToken).ConfigureAwait(false)).Registers
            : [];

    public Task StepInstructionAsync(int threadId, bool into, CancellationToken cancellationToken) =>
        Capabilities.SupportsSteppingGranularity
            ? _connection.RequestAsync(into ? "stepIn" : "next", new StepInArguments(threadId, Granularity: StepInArguments.Instruction), Json.StepInArguments, cancellationToken)
            : into ? StepInAsync(threadId, cancellationToken) : NextAsync(threadId, cancellationToken);

    public async Task<string> MakeObjectIdAsync(string expression, int? frameId, CancellationToken cancellationToken) =>
        Capabilities.SupportsObjectIds
            ? (await _connection.RequestAsync("codalus/makeObjectId", new MakeObjectIdArguments(expression, frameId), Json.MakeObjectIdArguments, Json.ObjectIdResponse, cancellationToken).ConfigureAwait(false)).Name
            : throw new DapException("codalus/makeObjectId", "This debugger doesn't make object IDs.");

    public Task DeleteObjectIdAsync(string name, int? frameId, CancellationToken cancellationToken) =>
        Capabilities.SupportsObjectIds
            ? _connection.RequestAsync("codalus/deleteObjectId", new DeleteObjectIdArguments(name), Json.DeleteObjectIdArguments, cancellationToken)
            : Task.CompletedTask;

    /// <summary>The Codalus debugger's reverse request for an expression its evaluator doesn't read (M58).</summary>
    public const string CompileExpressionCommand = "codalus/compileExpression";

    /// <summary>The Codalus debugger's <c>codalus/freezeThread</c> (M58).</summary>
    public const string FreezeThreadCommand = "codalus/freezeThread";

    public Task FreezeThreadAsync(int threadId, bool frozen, CancellationToken cancellationToken) =>
        Capabilities.SupportsFreezingThreads
            ? _connection.RequestAsync(FreezeThreadCommand, new FreezeThreadArguments(threadId, frozen), Json.FreezeThreadArguments, cancellationToken)
            : throw new DapException(FreezeThreadCommand, "This debugger can't freeze threads.");

    public Task SetExceptionBreakpointsAsync(string[] filters, CancellationToken cancellationToken, ExceptionFilterOptions[]? options = null) =>
        _connection.RequestAsync("setExceptionBreakpoints", new SetExceptionBreakpointsArguments(filters, options), Json.SetExceptionBreakpointsArguments, cancellationToken);

    public Task ContinueAsync(int threadId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("continue", new ThreadArguments(threadId), Json.ThreadArguments, cancellationToken);

    public Task NextAsync(int threadId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("next", new ThreadArguments(threadId), Json.ThreadArguments, cancellationToken);

    public Task StepInAsync(int threadId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("stepIn", new ThreadArguments(threadId), Json.ThreadArguments, cancellationToken);

    public Task StepOutAsync(int threadId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("stepOut", new ThreadArguments(threadId), Json.ThreadArguments, cancellationToken);

    /// <summary>
    /// Pauses the program. DAP's pause names a thread, and netcoredbg refuses 0 (E_INVALIDARG): Break All (0) names the
    /// program's first thread, and netcoredbg stops every thread and reports that one.
    /// </summary>
    public async Task PauseAsync(int threadId, CancellationToken cancellationToken)
    {
        if (threadId == 0 && (await ThreadsOnceAttachedAsync(cancellationToken).ConfigureAwait(false)) is [var first, ..])
        {
            threadId = first.Id;
        }

        await _connection.RequestAsync("pause", new ThreadArguments(threadId), Json.ThreadArguments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The program's threads for Break All, once netcoredbg has the process. The session shows running from
    /// <c>configurationDone</c> on, but netcoredbg attaches in it, and fails <c>threads</c> with E_FAIL until it has
    /// handled the process's CreateProcess callback (its <c>CheckDebugProcess</c>). Two Break Alls get that answer
    /// (PR #97's Windows CI, the packaged WinUI app): one sent while the attach runs past netcoredbg's 15 seconds, which
    /// waits behind <c>configurationDone</c> (netcoredbg reads no request until it's answered) and is answered as soon
    /// as the attach gives up its own wait; and one sent once a late runtime's threads and modules were reported, which
    /// netcoredbg does before that callback. While a program on this machine runs, <c>threads</c> is asked again until
    /// netcoredbg answers it, for up to <see cref="LateRuntimeWait"/>; the session's end cancels the wait.
    /// </summary>
    /// <remarks>
    /// Making the start itself wait until <c>threads</c> answers would cover any request sent after it, but Break All is
    /// the only one the IDE sends while the program runs that needs the process: breakpoints and exception settings
    /// wait in netcoredbg for one, and threads, stacks and evaluations otherwise follow a stop, which netcoredbg reports
    /// only once it has the process. Waiting here leaves the start as it was, with no more requests for it to make.
    /// </remarks>
    private async Task<DapThread[]> ThreadsOnceAttachedAsync(CancellationToken cancellationToken)
    {
        Stopwatch? waited = null;
        while (true)
        {
            try
            {
                return await ThreadsAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (DapException ex) when (ex.Message.Contains("0x80004005", StringComparison.OrdinalIgnoreCase)
                                          && !cancellationToken.IsCancellationRequested
                                          && (waited is null || waited.Elapsed < LateRuntimeWait)
                                          && ProgramRuns())
            {
                if (waited is null)
                {
                    waited = Stopwatch.StartNew();
                    Log?.Invoke(this, "The debugger isn't attached to the program yet; Break All waits for it.");
                }
            }

            await Task.Delay(AttachPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>How often Break All asks netcoredbg for the threads again while it isn't attached yet.</summary>
    private static readonly TimeSpan AttachPollInterval = TimeSpan.FromMilliseconds(250);

    private bool ProgramRuns()
    {
        using var program = RunningProgram();
        return program is not null;
    }

    public async Task<DapThread[]> ThreadsAsync(CancellationToken cancellationToken) =>
        (await _connection.RequestAsync("threads", new EmptyArguments(), Json.EmptyArguments, Json.ThreadsResponse, cancellationToken).ConfigureAwait(false)).Threads;

    public Task<StackTraceResponse> StackTraceAsync(int threadId, int levels, CancellationToken cancellationToken) =>
        _connection.RequestAsync("stackTrace", new StackTraceArguments(threadId, 0, levels), Json.StackTraceArguments, Json.StackTraceResponse, cancellationToken);

    public async Task<Scope[]> ScopesAsync(int frameId, CancellationToken cancellationToken) =>
        (await _connection.RequestAsync("scopes", new ScopesArguments(frameId), Json.ScopesArguments, Json.ScopesResponse, cancellationToken).ConfigureAwait(false)).Scopes;

    public async Task<Variable[]> VariablesAsync(int variablesReference, CancellationToken cancellationToken) =>
        (await _connection.RequestAsync("variables", new VariablesArguments(variablesReference), Json.VariablesArguments, Json.VariablesResponse, cancellationToken).ConfigureAwait(false)).Variables;

    public async Task<Variable[]> VariablesAsync(int variablesReference, VariablesPage page, CancellationToken cancellationToken) =>
        (await _connection.RequestAsync("variables", new VariablesArguments(variablesReference, page.Filter, page.Start, page.Count), Json.VariablesArguments, Json.VariablesResponse, cancellationToken).ConfigureAwait(false)).Variables;

    /// <summary>
    /// Evaluates <paramref name="expression"/>. netcoredbg answers a request that runs past its fixed 15 seconds with
    /// <see cref="CommandTimeoutMessage"/> while the request goes on: its worker finishes it before it takes the next.
    /// On a loaded machine even a local's evaluation got there (PR #35's Windows CI: <c>i</c>, and a display's members),
    /// a session's first one also loading netcoredbg's expression compiler (Roslyn's parser, in netcoredbg's own
    /// runtime). An expression that only reads (<see cref="OnlyReads"/>) is asked once more then, which netcoredbg answers
    /// once the first is done; any other could do what it does twice.
    /// </summary>
    public async Task<EvaluateResponse> EvaluateAsync(string expression, int? frameId, string context, CancellationToken cancellationToken)
    {
        var arguments = new EvaluateArguments(expression, frameId, context);
        try
        {
            return await _connection.RequestAsync("evaluate", arguments, Json.EvaluateArguments, Json.EvaluateResponse, cancellationToken).ConfigureAwait(false);
        }
        catch (DapException ex) when (IsCommandTimeout(ex) && OnlyReads(expression) && !cancellationToken.IsCancellationRequested)
        {
            Log?.Invoke(this, $"The debugger took longer than its 15 seconds to evaluate {expression}; asking again.");
            return await _connection.RequestAsync("evaluate", arguments, Json.EvaluateArguments, Json.EvaluateResponse, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>netcoredbg's answer to a request that ran past its fixed 15 seconds (<c>COR_E_TIMEOUT</c>; the request goes on).</summary>
    public const string CommandTimeoutMessage = "Command execution timed out.";

    /// <summary>Whether netcoredbg gave up waiting for a request, not the request itself (<see cref="CommandTimeoutMessage"/>).</summary>
    public static bool IsCommandTimeout(Exception ex) => ex is DapException { Message: CommandTimeoutMessage };

    /// <summary>
    /// Whether an expression only reads: a name, or members of one (<c>i</c>, <c>order.Lines.Count</c>,
    /// <c>(order).Customer</c>), whose property getters the IDE runs again at every stop anyway. A call, an index, an
    /// assignment or an operator doesn't.
    /// </summary>
    public static bool OnlyReads(string expression) => OnlyReadsPattern().IsMatch(expression);

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(?:\(\s*)*@?[\p{L}_][\p{L}\p{Mn}\p{Nd}\p{Pc}]*\s*(?:\)\s*)*(?:\.\s*@?[\p{L}_][\p{L}\p{Mn}\p{Nd}\p{Pc}]*\s*(?:\)\s*)*)*$")]
    private static partial System.Text.RegularExpressions.Regex OnlyReadsPattern();

    public Task<SetVariableResponse> SetVariableAsync(int variablesReference, string name, string value, CancellationToken cancellationToken) =>
        _connection.RequestAsync("setVariable", new SetVariableArguments(variablesReference, name, value), Json.SetVariableArguments, Json.SetVariableResponse, cancellationToken);

    /// <summary>Assigns <paramref name="value"/> to an expression (a local, a field, a property) in the frame.</summary>
    public Task<SetExpressionResponse> SetExpressionAsync(string expression, string value, int? frameId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("setExpression", new SetExpressionArguments(expression, value, frameId), Json.SetExpressionArguments, Json.SetExpressionResponse, cancellationToken);

    public Task<ExceptionInfoResponse> ExceptionInfoAsync(int threadId, CancellationToken cancellationToken) =>
        _connection.RequestAsync("exceptionInfo", new ThreadArguments(threadId), Json.ThreadArguments, Json.ExceptionInfoResponse, cancellationToken);

    /// <summary>Ends the session: terminates a launched program, or detaches from an attached one.</summary>
    public async Task DisconnectAsync(bool terminateDebuggee, CancellationToken cancellationToken)
    {
        // An adapter that no longer answers (netcoredbg after its debuggee failed fast at start, M33) must not hold the
        // session open: after the timeout, disposing the adapter ends its process.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(DisconnectTimeout);
        try
        {
            await _connection.RequestAsync("disconnect", new DisconnectArguments(terminateDebuggee), Json.DisconnectArguments, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapConnectionLostException or DapException)
        {
            // Already gone.
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // No answer in time.
        }
    }

    /// <summary>Ends the adapter's process at once, with the processes it started where the OS allows (a launched program).</summary>
    public void Kill() => _process.Kill();

    /// <summary>Reads a body as <typeparamref name="T"/> (events).</summary>
    public static T? Read<T>(JsonElement body, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) =>
        body.ValueKind == JsonValueKind.Object ? body.Deserialize(info) : default;

    public async ValueTask DisposeAsync()
    {
        await ((Task)_process.Exited).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (!_process.Exited.IsCompleted)
        {
            _process.Kill();
        }

        await _connection.DisposeAsync().ConfigureAwait(false);
        await _process.DisposeAsync().ConfigureAwait(false);
    }
}
