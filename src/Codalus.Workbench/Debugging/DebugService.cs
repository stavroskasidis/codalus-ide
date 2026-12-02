using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using Codalus.Debugging;
using Codalus.Platform;
using Codalus.Workbench.Build;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Projects;

namespace Codalus.Workbench.Debugging;

public enum DebugState
{
    /// <summary>No debug session.</summary>
    Idle,

    /// <summary>Starting the adapter and the program.</summary>
    Starting,

    Running,

    /// <summary>Stopped at a breakpoint, a step, an exception or a pause.</summary>
    Stopped,
}

/// <summary>
/// Why the program stopped. <see cref="Exception"/> is set for exception stops. <see cref="Elapsed"/> is the time
/// from resuming the program (or starting it) to this stop, for PerfTips.
/// </summary>
public sealed record StopInfo(string Reason, int ThreadId, string? Description, ExceptionInfoResponse? Exception, TimeSpan? Elapsed = null);

/// <summary>
/// A stop another part of the IDE explains (M64b: the live agent's XAML breakpoints, which break into the debugger
/// from the app): the reason and description the stop shows, its frames (a frame for the XAML line in front, the
/// agent's own left out), the one selected, and the exception it reads as, if any.
/// </summary>
public sealed record ExplainedStop(string Reason, string Description, IReadOnlyList<StackFrame> Frames, StackFrame? Selected, ExceptionInfoResponse? Exception = null);

/// <summary>Explains stops that came from code of the IDE's own in the program (M64b).</summary>
public interface IStopExplainer
{
    /// <summary>Whether the stopped thread's frames are such a stop (cheap: its frames' names).</summary>
    bool Claims(IReadOnlyList<StackFrame> frames);

    /// <summary>The stop as it shows, or null to show it as the debugger reported it.</summary>
    Task<ExplainedStop?> ExplainAsync(IReadOnlyList<StackFrame> frames, CancellationToken cancellationToken);
}

/// <summary>A module the debuggee loaded (from the adapter's <c>module</c> events).</summary>
public sealed record DebugModule(string Id, string Name, string? Path, string? SymbolStatus, bool? IsOptimized, bool? IsUserCode, int Order);

/// <summary>A line of debugger output: <see cref="Category"/> is <c>stdout</c>, <c>stderr</c>, <c>console</c> (the debugger's own) or <c>important</c>.</summary>
public sealed record DebugOutput(string Category, string Text)
{
    /// <summary>
    /// The debugger's own account of the session (its adapter's log, its starts, what failed, why it ended), which a
    /// session's log keeps (<see cref="DebugSessionLog"/>); not the program's output, a logpoint's message or what the
    /// program writes to the debugger, which may hold its data.
    /// </summary>
    public bool IsDiagnostic { get; init; }

    /// <summary>
    /// The program of a session of several that it comes from (several startup projects, Start New Instance, an AppHost's
    /// or compose's session), once the session names its programs as it does their threads; null for the session's own
    /// lines and in a session of one program. The Debug Console shows it as a <c>[Program]</c> prefix and offers a view
    /// of each program (#648).
    /// </summary>
    public string? Program { get; init; }

    /// <summary><see cref="Text"/> with its <see cref="Program"/> before it, as a line of its own (a session's log).</summary>
    public string Labeled => Program is { } program ? $"[{program}] {Text}" : Text;

    /// <summary>A <c>console</c> line of the debugger's own (<see cref="IsDiagnostic"/>).</summary>
    public static DebugOutput Diagnostic(string text) => new("console", text) { IsDiagnostic = true };
}

/// <summary>
/// Debug sessions on netcoredbg (ADR 0007): launch or attach, breakpoints (with client-side hit counts and logpoints),
/// stepping, threads, frames, variables and evaluation. One session at a time, which may span a server and its page
/// in the browser (a compound session, ADR 0027). Events may be raised on any thread.
/// </summary>
public sealed class DebugService : IAsyncDisposable
{
    public const string ExceptionsAll = "all";
    public const string ExceptionsUserUnhandled = "user-unhandled";

    private readonly Func<string?> _resolveAdapter;
    private readonly Func<string?> _resolveX64Adapter;
    private readonly Lock _gate = new();
    private readonly Dictionary<int, BreakpointSpec> _adapterBreakpoints = [];
    private readonly Dictionary<BreakpointSpec, int> _hits = [];
    private readonly Dictionary<int, FunctionBreakpointSpec> _adapterFunctionBreakpoints = [];
    private readonly HashSet<int> _runToIds = [];
    private readonly List<BreakpointLocation> _hitLocations = [];
    private readonly Dictionary<string, DebugModule> _modules = new(StringComparer.Ordinal);

    /// <summary>
    /// <see cref="_modules"/> in load order, sorted once after they change (null until then); and whether each module
    /// path asked about is the solution's code (M56): the data tip asked for each member of an object, and each asking
    /// copied and sorted every module and scanned every project.
    /// </summary>
    private IReadOnlyList<DebugModule>? _moduleList;
    private readonly Dictionary<string, bool> _userCode = new(SolutionService.PathComparer);

    /// <summary>Counts the changes to the modules and projects <see cref="_userCode"/>'s answers come from (under <see cref="_gate"/>).</summary>
    private int _userCodeGeneration;
    private readonly List<DebugProcess> _processes = [];
    private readonly List<int> _terminalProcesses = [];
    private RunTarget? _runTo;
    private long _resumedAt;
    private IDebugAdapter? _adapter;
    private bool _attached;
    private volatile bool _stopRequested;
    private int _exitCode;

    /// <summary>Whether the adapter sent the program's <c>exited</c> event in this session.</summary>
    private volatile bool _exitReported;
    private CancellationTokenSource _session = new();

    /// <summary>Completes when the current session has ended (and when there is none).</summary>
    private TaskCompletionSource _ended = Completed();
    private TaskCompletionSource<int> _process = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A Run to Cursor in progress: where to, and whether other breakpoints are skipped (Force Run to Cursor).</summary>
    private sealed record RunTarget(BreakpointLocation Location, bool Force);

    /// <param name="resolveAdapter">Finds netcoredbg (<see cref="DebugAdapterLocator.Resolve"/>).</param>
    /// <param name="resolveX64Adapter">
    /// Finds the x64 netcoredbg, for programs that run as x64 on an Arm64 machine (M33, ADR 0030); by default
    /// <see cref="DebugAdapterLocator.ResolveX64"/>.
    /// </param>
    public DebugService(Func<string?> resolveAdapter, Func<string?>? resolveX64Adapter = null)
    {
        _resolveAdapter = resolveAdapter;
        _resolveX64Adapter = resolveX64Adapter ?? DebugAdapterLocator.ResolveX64;
        Breakpoints.Changed += (_, path) => _ = SyncBreakpointsAsync(path);
        Breakpoints.FunctionsChanged += (_, _) => _ = SyncFunctionBreakpointsAsync();
        ExceptionSettings.Changed += (_, _) => _ = ApplyExceptionSettingsAsync();
    }

    public BreakpointStore Breakpoints { get; } = new();

    /// <summary>Data tips pinned to source lines, evaluated again at each pause (M14b).</summary>
    public PinnedDataTipStore PinnedTips { get; } = new();

    /// <summary>Which exceptions break when thrown (applied to a running session as they change).</summary>
    public ExceptionSettings ExceptionSettings { get; } = new();

    public bool JustMyCode { get; set; } = true;

    /// <summary>
    /// The desktop-CLR (.NET Framework) debugger adapter (M43b, ADR 0076): <c>codalus-debughost --netfx-dap</c> by
    /// default; null when it isn't installed.
    /// </summary>
    public Func<DebugAdapterStartInfo?> DesktopClrAdapter { get; set; } = DefaultDesktopClrAdapter;

    /// <summary>Whether a launched program runs on the desktop CLR: on Windows, a managed <c>.exe</c> (M43b).</summary>
    public Func<string, bool> IsDesktopClrProgram { get; set; } = program => OperatingSystem.IsWindows() && DesktopClr.IsManagedExecutable(program);

    /// <summary>Whether a process to attach to runs the desktop CLR (and not CoreCLR), on Windows (M43b).</summary>
    public Func<int, bool> IsDesktopClrProcess { get; set; } = processId => OperatingSystem.IsWindows() && DesktopClr.RunsDesktopClr(processId);

    private static DebugAdapterStartInfo? DefaultDesktopClrAdapter() =>
        DebugCompanion.Resolve() is { } host ? new DebugAdapterStartInfo(host.FileName, [.. host.Arguments, DesktopClr.AdapterArgument], host.WorkingDirectory) : null;

    /// <summary>
    /// The .NET Framework debugger for 32-bit programs (M58b, ADR 0094): the debugger's <c>win-x86</c> bundle, a 32-bit
    /// process as ICorDebug needs for a 32-bit program, which the shell downloads on first use after asking (a
    /// component); it answers null when the user declined or it couldn't be had. Null here: this installation offers
    /// none, and the 64-bit adapter says what to change in the project.
    /// </summary>
    public Func<CancellationToken, Task<DebugAdapterStartInfo?>>? X86DesktopClrAdapter { get; set; }

    /// <summary>Whether a .NET Framework program runs as a 32-bit process (x86, or AnyCPU with Prefer32Bit).</summary>
    public Func<string, bool> Is32BitDesktopClrProgram { get; set; } = DesktopClr.Runs32Bit;

    /// <summary>Whether a .NET Framework process to attach to is a 32-bit one.</summary>
    public Func<int, bool> Is32BitDesktopClrProcess { get; set; } = DesktopClr.Runs32Bit;

    /// <summary>Starts the desktop-CLR adapter (the 32-bit one for a 32-bit program, when there is one), or says it isn't installed.</summary>
    private async Task<DebugAdapter> StartDesktopClrAdapterAsync(CancellationToken cancellationToken, bool x86 = false)
    {
        var info = (x86 && X86DesktopClrAdapter is { } resolve ? await resolve(cancellationToken).ConfigureAwait(false) : null)
            ?? DesktopClrAdapter()
            ?? throw new InvalidOperationException("The .NET Framework debugger (codalus-debughost) wasn't found next to Codalus IDE (debughost/), or in CODALUS_DEBUGHOST.");
        return await DebugAdapter.StartAsync(info, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The <c>debug.adapter</c> setting's value for netcoredbg, the fallback since M58 (ADR 0094).</summary>
    public const string NetcoredbgAdapter = "netcoredbg";

    /// <summary>The <c>debug.adapter</c> setting's value for Codalus IDE's own adapter: the default since M58 (ADR 0094).</summary>
    public const string CodalusAdapter = "codalus";

    /// <summary>Overrides <c>debug.adapter</c>: <c>netcoredbg</c> or <c>codalus</c> (the tests' <c>debug-codalus</c> shard).</summary>
    public const string AdapterVariable = "CODALUS_DEBUG_ADAPTER";

    /// <summary>
    /// The adapter that debugs .NET (CoreCLR) programs here, read as each session starts: <c>codalus</c>, Codalus
    /// IDE's own (<c>codalus-debughost --clr-dap</c>, ADR 0086), the default since M58 (ADR 0094), also when nothing is
    /// set; or <c>netcoredbg</c>, the fallback, supported in 1.0 (ADR 0105). <see cref="AdapterVariable"/> overrides it. Remote
    /// targets, .NET Framework programs and x64 programs on Apple silicon don't follow it.
    /// </summary>
    public Func<string?> AdapterSetting { get; set; } = () => null;

    /// <summary>CoreCLR's adapter of our own (M54): <c>codalus-debughost --clr-dap</c> by default; null when it isn't installed.</summary>
    public Func<DebugAdapterStartInfo?> CoreClrAdapter { get; set; } = DefaultCoreClrAdapter;

    /// <summary>Whether a process runs as x64 on an Arm64 Mac (under Rosetta 2), which keeps netcoredbg 3.1.3 (ADR 0030).</summary>
    public Func<int, bool> IsX64ProcessOnArm64Mac { get; set; } = DefaultIsX64ProcessOnArm64Mac;

    /// <summary>Whether sessions use Codalus IDE's adapter: unless the setting, or the variable over it, asks for netcoredbg.</summary>
    public bool UsesCodalusAdapter =>
        !string.Equals((Environment.GetEnvironmentVariable(AdapterVariable) is { Length: > 0 } variable ? variable : AdapterSetting())?.Trim(), NetcoredbgAdapter, StringComparison.OrdinalIgnoreCase);

    private static DebugAdapterStartInfo? DefaultCoreClrAdapter() =>
        DebugCompanion.Resolve() is { } host ? new DebugAdapterStartInfo(host.FileName, [.. host.Arguments, Codalus.Debugging.CoreClrAdapter.AdapterArgument], host.WorkingDirectory) : null;

    private static bool DefaultIsX64ProcessOnArm64Mac(int processId)
    {
        if (!OperatingSystem.IsMacOS() || System.Runtime.InteropServices.RuntimeInformation.OSArchitecture != System.Runtime.InteropServices.Architecture.Arm64)
        {
            return false;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.MainModule?.FileName is { } path && DebugAdapterLocator.RunsAsX64OnArm64Mac(path);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts Codalus IDE's CoreCLR adapter, or says it isn't installed; with <paramref name="terminal"/>, it can start
    /// programs there (its launcher, through <c>runInTerminal</c>, M54b).
    /// </summary>
    private async Task<DebugAdapter> StartCoreClrAdapterAsync(CancellationToken cancellationToken, ITerminalLauncher? terminal = null, bool x64 = false)
    {
        // An x64 program on Apple silicon is debugged by the x64 bundle of the same debugger (M58b), a component.
        var info = x64
            ? (X64CoreClrAdapter is { } resolve ? await resolve(cancellationToken).ConfigureAwait(false) : null)
                ?? throw new InvalidOperationException("The Codalus debugger for x64 programs (a component, downloaded on first use) isn't installed. Install it from the Components page, or set debug.adapter to netcoredbg to debug this program with netcoredbg.")
            : CoreClrAdapter() ?? throw new InvalidOperationException("The Codalus debugger (codalus-debughost) wasn't found next to Codalus IDE (debughost/), or in CODALUS_DEBUGHOST.");
        return await DebugAdapter.StartAsync(info, cancellationToken, terminal, ExpressionCompiler).ConfigureAwait(false);
    }

    /// <summary>
    /// The Codalus debugger for x64 programs on Apple silicon (M58b, ADR 0094): its <c>osx-x64</c> bundle, which the shell
    /// downloads on first use after asking (a component); it answers null when the user declined or it couldn't be had.
    /// Null here: this installation offers none, and netcoredbg's x64 build debugs those programs.
    /// </summary>
    public Func<CancellationToken, Task<DebugAdapterStartInfo?>>? X64CoreClrAdapter { get; set; }

    /// <summary>
    /// The debugger on another machine, through its pipe transport, its paths mapped to this machine's. The Codalus
    /// debugger there (M58b) gets the expression compiler too, asked with this machine's path of the frame's source;
    /// the program's console is the Debug Console (no terminal on that side).
    /// </summary>
    private async Task<PathMappingDebugAdapter> StartRemoteAdapterAsync(DebugAdapterStartInfo info, SourceMap map, CancellationToken cancellationToken, bool localBuild = false)
    {
        if (!info.IsCodalus)
        {
            return new PathMappingDebugAdapter(await DebugAdapter.StartAsync(info, cancellationToken).ConfigureAwait(false), map);
        }

        AnnounceAdapter(null);
        var compiler = ExpressionCompiler is { } compile
            ? (Func<CompileExpressionArguments, CancellationToken, Task<CompileExpressionResponse>>)((request, ct) => compile(request with { SourcePath = map.ToLocal(request.SourcePath), ModulePath = null }, ct))
            : null;
        return new PathMappingDebugAdapter(await DebugAdapter.StartAsync(info, cancellationToken, terminal: null, compiler).ConfigureAwait(false), map) { LocalBuild = localBuild };
    }

    /// <summary>
    /// The Codalus debugger's launch on another machine: the program, its arguments and environment as they are there.
    /// The symbol options stay here (their folders are this machine's), and the views are the client's as locally. The
    /// sources are this machine's (<see cref="NetFxDebugArguments.SourcesOnClient"/>).
    /// </summary>
    private NetFxDebugArguments RemoteCoreClrArguments(LaunchArguments arguments) =>
        new(arguments.Program, arguments.Args, arguments.Cwd, arguments.Env, JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering, Name: ".NET", Type: "coreclr", ClientViews: CollectionViews.ViewedTypes) { SourcesOnClient = true };

    /// <summary>
    /// Compiles the expressions the Codalus debugger's own evaluator doesn't read (M58: lambdas, LINQ, Visual Basic),
    /// where the frame is stopped; the shell sets it to the language host's compiler. Null: those expressions say what
    /// the evaluator didn't read.
    /// </summary>
    public Func<CompileExpressionArguments, CancellationToken, Task<CompileExpressionResponse>>? ExpressionCompiler { get; set; }

    /// <summary>Codalus IDE's CoreCLR adapter's launch arguments for a plan (M54): the desktop-CLR adapter's, as a launch of .NET.</summary>
    public NetFxDebugArguments CoreClrArguments(LaunchPlan plan) =>
        DesktopClrArguments(plan with { Environment = WithHotReloadAgent(plan.Environment) }, newConsole: false) with { Name = ".NET", Type = "coreclr" };

    /// <summary>
    /// The pipe the programs this debugger launches report to for Hot Reload (ADR 0090): through the startup hook, they
    /// call their <c>[MetadataUpdateHandler]</c>s after each edit the debugger applied.
    /// </summary>
    public HotReloadAgents? HotReloadAgents { get; set; }

    /// <summary>The plan's environment with the startup hook's Hot Reload agent, when there is a hook and a pipe.</summary>
    private IReadOnlyDictionary<string, string> WithHotReloadAgent(IReadOnlyDictionary<string, string> planned)
    {
        if (StartupHook is not { } hook || HotReloadAgents is not { } agents)
        {
            return planned;
        }

        var environment = new Dictionary<string, string>(planned, StringComparer.Ordinal);
        BrowserHotReload.PrependStartupHook(environment, hook);
        var (name, value) = agents.Variable();
        environment[name] = value;
        return environment;
    }

    /// <summary>
    /// Whether a local launch of <paramref name="plan"/> uses Codalus IDE's adapter; when the setting asks for it but the
    /// program can't, the Debug Console says why it is netcoredbg's.
    /// </summary>
    private bool UseCodalusAdapter(LaunchPlan plan)
    {
        if (!UsesCodalusAdapter)
        {
            return false;
        }

        var reason = X64Fallback(plan);
        AnnounceAdapter(reason);
        if (reason is null && RunsAsX64OnAppleSilicon(plan) && plan.StartsWithoutStartupHooks)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic(NoStartupHooksNote));
        }

        return reason is null;
    }

    /// <summary>
    /// Said before an x64 program of .NET Core 2.0 or 2.1 starts on Apple silicon. The Codalus debugger's x64 build holds
    /// a program at its start in the startup hook (ADR 0094's amendment), which these two runtimes don't run, so it
    /// attaches once the program runs. They were netcoredbg's for a day (2026-11-12), until the old-.NET matrix ran on
    /// macOS 26: netcoredbg's x64 build ended with a segmentation fault on every x64 program there (run 43337656697).
    /// </summary>
    internal const string NoStartupHooksNote =
        ".NET Core 2.0 and 2.1 run no startup hooks, which is how an x64 program is held at its start on Apple silicon: the debugger attaches once this program runs, about five seconds in. "
        + "Breakpoints in its first lines are passed, and a program that ends sooner isn't debugged.\n";

    /// <summary>Whether a local launch of <paramref name="plan"/> will use Codalus IDE's adapter (nothing said).</summary>
    public bool WillUseCodalusAdapter(LaunchPlan plan) => UsesCodalusAdapter && X64Fallback(plan) is null;

    /// <summary>Why an x64 program on Apple silicon is netcoredbg's to launch, or null: this installation has no x64 build of the Codalus debugger.</summary>
    private string? X64Fallback(LaunchPlan plan) =>
        RunsAsX64OnAppleSilicon(plan) && X64CoreClrAdapter is null ? "it runs as x64 on Apple silicon" : null;

    private static bool RunsAsX64OnAppleSilicon(LaunchPlan plan) => plan.RunsAsX64 || DebugAdapterLocator.RunsAsX64OnArm64Mac(plan.FileName);

    /// <summary>Whether an attach to <paramref name="processId"/> uses Codalus IDE's adapter, as for a launch.</summary>
    private bool UseCodalusAdapter(int processId)
    {
        if (!UsesCodalusAdapter)
        {
            return false;
        }

        var reason = IsX64ProcessOnArm64Mac(processId) && X64CoreClrAdapter is null ? "it runs as x64 on Apple silicon" : null;
        AnnounceAdapter(reason);
        return reason is null;
    }

    /// <summary>Codalus IDE's CoreCLR adapter's attach arguments (M54).</summary>
    private NetFxDebugArguments CoreClrAttach(int processId) =>
        new(ProcessId: processId, JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering, Name: ".NET Attach", Type: "coreclr", Request: "attach");

    /// <summary>The Debug Console's first line under the Codalus debugger: the adapter, or why it isn't (M54).</summary>
    private void AnnounceAdapter(string? fallback) =>
        Output?.Invoke(this, DebugOutput.Diagnostic(fallback is null
            ? "Debugging with the Codalus debugger.\n"
            : $"Debugging with netcoredbg: {fallback}, which the Codalus debugger doesn't debug yet.\n"));

    /// <summary>The desktop-CLR adapter's launch arguments for a plan (M43b).</summary>
    public NetFxDebugArguments DesktopClrArguments(LaunchPlan plan, bool newConsole) =>
        new(plan.FileName, [.. plan.SplitArguments()], plan.WorkingDirectory, new Dictionary<string, string>(plan.Environment), JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering, NewConsole: newConsole,
            ClientViews: CollectionViews.ViewedTypes,
            Symbols: Symbols?.Invoke());

    /// <summary>
    /// Whether a stop in one of several startup projects' programs pauses the others (M58, <c>debug.breakAllProcesses</c>),
    /// read as such a session starts; on when unset.
    /// </summary>
    public Func<bool>? BreakAllProcesses { get; set; }

    /// <summary>Step over properties and operators (netcoredbg's <c>enableStepFiltering</c>, M14b).</summary>
    public bool StepFiltering { get; set; } = true;

    /// <summary>The modules the debuggee loaded, in load order.</summary>
    public IReadOnlyList<DebugModule> Modules
    {
        get
        {
            lock (_gate)
            {
                return _moduleList ??= [.. _modules.Values.OrderBy(m => m.Order)];
            }
        }
    }

    /// <summary>
    /// The modules changed, under <see cref="_gate"/> with the change itself: their list is sorted again when next read,
    /// and what's user code is asked again (an answer being made from the list before is dropped).
    /// </summary>
    private void ModulesUpdated()
    {
        _moduleList = null;
        UserCodeUpdated();
    }

    /// <summary>What's user code is asked again, under <see cref="_gate"/>: an answer being made meanwhile isn't kept.</summary>
    private void UserCodeUpdated()
    {
        _userCode.Clear();
        _userCodeGeneration++;
    }

    /// <summary>The solution's projects changed (<see cref="IsUserModule"/>'s answers may have): user code is asked again.</summary>
    public void UserCodeChanged()
    {
        lock (_gate)
        {
            UserCodeUpdated();
        }
    }

    /// <summary>A module was loaded, changed or unloaded (or the list was cleared).</summary>
    public event EventHandler? ModulesChanged;

    /// <summary>Whether a Run to Cursor is in progress.</summary>
    public bool IsRunningToCursor => _runTo is not null;

    public DebugState State { get; private set; }

    public bool IsActive => State != DebugState.Idle;

    /// <summary>Whether the session attached to a running process (Stop detaches instead of terminating).</summary>
    public bool IsAttached => _adapter is CompoundDebugAdapter { Independent: true } programs ? programs.AllAttached : _attached;

    /// <summary>
    /// Whether the session's end was asked for (Stop, Detach All), and not the program's or the debugger's: read in the
    /// <see cref="Ended"/> handler (#75 tells a Stop from <c>dotnet watch</c> restarting the server).
    /// </summary>
    public bool StopRequested => _stopRequested;

    /// <summary>Completes when the current session has ended (at once when there is none).</summary>
    public Task Completion => _ended.Task;

    /// <summary>Starts programs in the integrated terminal (M14c); without it, launches use the Debug Console.</summary>
    public ITerminalLauncher? Terminal { get; set; }

    /// <summary>Starts programs in console windows of their own (Windows, <see cref="DebugConsoleKind.Window"/>).</summary>
    public ConsoleWindowLauncher? ConsoleWindows { get; set; }

    /// <summary>The startup hook that holds a program launched in the terminal until the debugger attached (<see cref="HeldLaunch"/>).</summary>
    public string? StartupHook { get; set; }

    /// <summary>How long a program launched in the terminal may take to reach the startup hook.</summary>
    public TimeSpan TerminalStartTimeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>The session's programs (several with multiple startup projects, M14c), for the Processes window.</summary>
    public IReadOnlyList<DebugProcess> Processes
    {
        get
        {
            lock (_gate)
            {
                return [.. _processes];
            }
        }
    }

    /// <summary>A program of the session started, got its process id, or ended.</summary>
    public event EventHandler? ProcessesChanged;

    /// <summary>
    /// Whether Detach All leaves the programs running: each was attached to or launched in the terminal (a program
    /// launched with the Debug Console has the debugger's console, and ends with it).
    /// </summary>
    public bool CanDetach
    {
        get
        {
            lock (_gate)
            {
                return State != DebugState.Idle && _processes.Count > 0 && _processes.Where(p => !p.Ended).All(p => p.CanDetach);
            }
        }
    }

    private void UpdateProcess(int index, Func<DebugProcess, DebugProcess> update)
    {
        lock (_gate)
        {
            if (index < 0 || index >= _processes.Count)
            {
                return;
            }

            _processes[index] = update(_processes[index]);
        }

        ProcessesChanged?.Invoke(this, EventArgs.Empty);
    }

    public StopInfo? CurrentStop { get; private set; }

    /// <summary>The debuggee's process id, once the adapter reported it (DAP <c>process</c> event) or after an attach.</summary>
    public int? ProcessId { get; private set; }

    /// <summary>The session's state and what its adapter is waiting for (<see cref="IDebugAdapter.Describe"/>), for a session that stopped making progress.</summary>
    public string Describe() =>
        $"{State}, process {ProcessId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "not reported"}; {(_adapter is { } adapter ? adapter.Describe() : "no adapter")}";

    public IReadOnlyList<DapThread> Threads { get; private set; } = [];

    /// <summary>
    /// The id the Threads window shows for <paramref name="threadId"/>, one of <see cref="Threads"/>: its program's own (the
    /// OS thread's), where the session's ids encode the program's place (#547: every session is one of programs).
    /// </summary>
    public int DisplayThreadId(int threadId) => _adapter is { } adapter ? adapter.DisplayThreadId(threadId) : threadId;

    public int? SelectedThreadId { get; private set; }

    /// <summary>The selected thread's frames while stopped.</summary>
    public IReadOnlyList<StackFrame> Frames { get; private set; } = [];

    public StackFrame? SelectedFrame { get; private set; }

    public event EventHandler? StateChanged;

    /// <summary>The program stopped (after <see cref="Frames"/> and <see cref="Threads"/> were loaded).</summary>
    public event EventHandler<StopInfo>? Stopped;

    /// <summary>A different frame or thread was selected.</summary>
    public event EventHandler? FrameChanged;

    /// <summary>A thread was frozen or thawed (M58): <see cref="Threads"/> changed without a stop.</summary>
    public event EventHandler? ThreadsChanged;

    public event EventHandler<DebugOutput>? Output;

    /// <summary>The session ended (the exit code when the program exited).</summary>
    public event EventHandler<int?>? Ended;

    /// <summary>A session's start failed, with why (what the start then throws): its log says so (<see cref="DebugSessionLog"/>).</summary>
    public event EventHandler<string>? StartFailed;

    // ------------------------------------------------------------------ start and stop

    /// <summary>
    /// Starts a plugin's debug adapter (API 1.0, M22a) and sends <paramref name="launch"/> (the launch configuration, its
    /// variables expanded) as its <c>launch</c> request. The session is as any other: breakpoints, stepping, the Debug
    /// Console. Throws when the adapter doesn't start or refuses the launch.
    /// </summary>
    /// <returns>Its index in <see cref="Processes"/>: it joined the running session (#547), or began one (0).</returns>
    public Task<int> LaunchAdapterAsync(string name, DebugAdapterStartInfo adapter, System.Text.Json.JsonElement launch, CancellationToken cancellationToken) =>
        StartOrJoinAsync(
            name,
            async ct => await DebugAdapter.StartAsync(adapter, ct, Terminal).ConfigureAwait(false),
            started => started.LaunchAsync(launch, DapJsonContext.Default.JsonElement, cancellationToken),
            attached: false,
            new DebugProcess(name, null, DebugProcess.Launched, null),
            cancellationToken);

    /// <summary>
    /// Launches <paramref name="launch"/> in the running session of programs as one more, once it has joined (#547), or
    /// in a session of its own that others can join. Throws when it couldn't start.
    /// </summary>
    /// <returns>Its index in <see cref="Processes"/>.</returns>
    public async Task<int> LaunchOrJoinAsync(DebugLaunch launch, CancellationToken cancellationToken)
    {
        if (CanAddLaunch)
        {
            var (index, joined) = AddLaunch(launch, cancellationToken);
            return await joined.ConfigureAwait(false)
                ? index
                : throw new InvalidOperationException($"{launch.Name} didn't start (see the Debug Console).");
        }

        await LaunchAsync([launch], cancellationToken, joinable: true).ConfigureAwait(false);
        return 0;
    }

    /// <summary>
    /// Debugs a program that something else starts with the startup hook (ADR 0115: a CoreCLR app that the iOS SDK's
    /// <c>Run</c> target builds, installs and starts in a simulator): the Codalus debugger waits for the hook to report
    /// in <paramref name="waitFolder"/>, the program's <c>CODALUS_DEBUG_WAIT</c>, attaches and lets it go. Stopping the
    /// session ends the program. Throws when the debugger isn't installed, the program never reports, or
    /// <paramref name="cancellationToken"/> is cancelled (its start failed).
    /// </summary>
    public Task LaunchWaitingAsync(string name, string waitFolder, CancellationToken cancellationToken) =>
        StartAsync(
            async ct => await StartCoreClrAdapterAsync(ct).ConfigureAwait(false),
            adapter => adapter.LaunchAsync(WaitingArguments(name, waitFolder), DapJsonContext.Default.NetFxDebugArguments, cancellationToken),
            attached: false,
            [new DebugProcess(name, null, DebugProcess.Launched, null)],
            cancellationToken);

    /// <summary>
    /// The Codalus debugger of an app on an Android device or emulator (ADR 0116): <paramref name="adapter"/> starts it
    /// there (through adb), and it waits for the app that reports in <paramref name="waitFolder"/>, a folder of the
    /// device's. The sources and the symbol options are this machine's, as for a remote target.
    /// </summary>
    public Task LaunchWaitingAsync(string name, string waitFolder, DebugAdapterStartInfo adapter, CancellationToken cancellationToken) =>
        StartAsync(
            async ct => await DebugAdapter.StartAsync(adapter, ct, terminal: null, ExpressionCompiler).ConfigureAwait(false),
            started => started.LaunchAsync(WaitingArguments(name, waitFolder) with { Symbols = null, SourcesOnClient = true }, DapJsonContext.Default.NetFxDebugArguments, cancellationToken),
            attached: false,
            [new DebugProcess(name, null, DebugProcess.Launched, null)],
            cancellationToken);

    /// <summary>
    /// Debugs an app with the in-app debugger in it (ADR 0117: on an iPhone or iPad), over <paramref name="connection"/>
    /// to it: the session is the Codalus debugger's, its launch attaches to the app's own process, and the app's
    /// sources are this machine's. Stopping the session ends the app. Throws when the launch fails.
    /// </summary>
    public Task LaunchInAppAsync(string name, InAppConnection connection, string device, CancellationToken cancellationToken) =>
        StartAsync(
            async ct => await DebugAdapter.StartAsync(connection.Adapter(device), ct, terminal: null, ExpressionCompiler).ConfigureAwait(false),
            adapter => adapter.LaunchAsync(InAppArguments(name), DapJsonContext.Default.NetFxDebugArguments, cancellationToken),
            attached: false,
            [new DebugProcess(name, null, DebugProcess.Launched, null)],
            cancellationToken);

    /// <summary>The in-app debugger's launch arguments for the app <paramref name="name"/>.</summary>
    internal NetFxDebugArguments InAppArguments(string name) =>
        new(name, JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering, Name: ".NET", Type: "coreclr", ClientViews: CollectionViews.ViewedTypes, Symbols: Symbols?.Invoke()) { InProcess = true, SourcesOnClient = true };

    /// <summary>The Codalus debugger's launch arguments for a program that reports in <paramref name="waitFolder"/>.</summary>
    internal NetFxDebugArguments WaitingArguments(string name, string waitFolder) =>
        new(name, JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering, Name: ".NET", Type: "coreclr", ClientViews: CollectionViews.ViewedTypes, Symbols: Symbols?.Invoke()) { WaitFolder = waitFolder };

    /// <summary>Starts <paramref name="plan"/> under the debugger. Throws when no adapter is installed or the launch fails.</summary>
    public Task LaunchAsync(LaunchPlan plan, CancellationToken cancellationToken) =>
        LaunchAsync([new DebugLaunch(ProgramName(plan), plan)], cancellationToken, joinable: true);

    private LaunchArguments Arguments(LaunchPlan plan) =>
        new(plan.FileName, [.. plan.SplitArguments()], plan.WorkingDirectory, new Dictionary<string, string>(plan.Environment), JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering);

    /// <summary>
    /// Starts <paramref name="launches"/> under the debugger (M14c). One program is one session as before; several
    /// (multiple startup projects) are one compound session, each program on a netcoredbg of its own, which lasts
    /// until the last one ends. A program in the terminal starts there and the debugger attaches; a program in a WSL
    /// distribution runs under netcoredbg there. Throws when the first program can't start; a later one that can't
    /// is reported in the Debug Console and the others go on.
    /// </summary>
    /// <param name="compound">A compound session even for one program, so programs can join it later (<see cref="AddLaunch"/>, M17b).</param>
    /// <param name="joinable">
    /// A compound session too, which looks like a one-program session until another program joins (#547: one
    /// project's F5, which Debug → Start New Instance can add programs to): its threads and exit don't carry the
    /// program's name until then (<see cref="CompoundDebugAdapter.NamesSoleProgram"/>).
    /// </param>
    public async Task LaunchAsync(IReadOnlyList<DebugLaunch> launches, CancellationToken cancellationToken, bool compound = false, bool joinable = false)
    {
        if (launches.Count == 0)
        {
            throw new ArgumentException("Nothing to launch.", nameof(launches));
        }

        if (launches.Count > CompoundDebugAdapter.MaxParts)
        {
            throw new InvalidOperationException($"A debug session starts at most {CompoundDebugAdapter.MaxParts.ToString(CultureInfo.InvariantCulture)} programs.");
        }

        var parts = launches.Select((launch, index) => Part(launch, index, cancellationToken)).ToList();
        if (parts.Count == 1 && !compound && !joinable)
        {
            await StartAsync(parts[0].CreateAsync, adapter => parts[0].StartAsync(adapter), attached: false, [parts[0].Process], cancellationToken, parts[0].ConfiguredAsync).ConfigureAwait(false);
            return;
        }

        await StartAsync(
            async ct =>
            {
                var compound = new CompoundDebugAdapter(await parts[0].CreateAsync(ct).ConfigureAwait(false), parts[0].Name, independent: true)
                {
                    BreakAllOnStop = BreakAllProcesses?.Invoke() ?? true,
                    NamesSoleProgram = !joinable || parts.Count > 1,
                };
                compound.Reserve(parts.Count - 1); // the session waits for the others, even if the first program ends at once
                compound.PartChanged += OnPartChanged;
                return compound;
            },
            compound => parts[0].StartAsync(compound.Primary),
            attached: false,
            [.. parts.Select(p => p.Process)],
            cancellationToken,
            parts[0].ConfiguredAsync).ConfigureAwait(false);

        foreach (var part in parts.Skip(1))
        {
            if (_adapter is not CompoundDebugAdapter session)
            {
                return; // the session ended meanwhile
            }

            await using var released = new AsyncRelease(session);

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
            try
            {
                await JoinAsync(session, part, linked.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is DapException or DapConnectionLostException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException or OperationCanceledException)
            {
                UpdateProcess(part.Index, p => p with { Ended = true });
                Output?.Invoke(this, DebugOutput.Diagnostic($"[{part.Name}] Could not start: {ex.Message}\n"));
            }
        }
    }

    /// <summary>Releases a compound session's reserved place for a program once it joined or failed to.</summary>
    private sealed class AsyncRelease(CompoundDebugAdapter session) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => new(session.ReleaseAsync());
    }

    /// <summary>
    /// Adds a program to the running multi-program session (an Aspire AppHost's projects, M17b, ADR 0043). Returns at
    /// once with its index in <see cref="Processes"/>, where its process id and exit appear, and <c>Joined</c>, which
    /// completes once the program joined (true) or couldn't start (false: it is marked ended, and the Debug Console says
    /// why). The start isn't waited for: netcoredbg's, made again when it times out, can take minutes on a loaded
    /// machine, and the AppHost's orchestrator gives the IDE 120 seconds to answer its request for the program
    /// (<c>DCP_IDE_REQUEST_TIMEOUT_SECONDS</c>); past them it gave up on the project, which never ran in its eyes
    /// (the Aspire F5 test on Windows CI). Throws when no such session runs or it is full.
    /// </summary>
    public (int Index, Task<bool> Joined) AddLaunch(DebugLaunch launch, CancellationToken cancellationToken)
    {
        if (_adapter is not CompoundDebugAdapter { Independent: true } session)
        {
            throw new InvalidOperationException("No multi-program debug session is running.");
        }

        LaunchPart part;
        lock (_gate)
        {
            if (_processes.Count >= CompoundDebugAdapter.MaxParts)
            {
                throw new InvalidOperationException($"A debug session holds at most {CompoundDebugAdapter.MaxParts.ToString(CultureInfo.InvariantCulture)} programs.");
            }

            part = Part(launch, _processes.Count, cancellationToken);
            _processes.Add(part.Process);
        }

        ProcessesChanged?.Invoke(this, EventArgs.Empty);
        var token = _session.Token;
        return (part.Index, Task.Run(() => JoinAddedAsync(session, part, token, cancellationToken), CancellationToken.None));
    }

    /// <summary>
    /// Ends the program at <paramref name="index"/> of the running multi-program session alone (M63: a compose service
    /// stopped, detached or restarted while the others run); the session goes on while another program runs. Nothing
    /// happens when it ended already.
    /// </summary>
    public async Task EndProgramAsync(int index)
    {
        if (_adapter is not CompoundDebugAdapter { Independent: true } session)
        {
            throw new InvalidOperationException("No multi-program debug session is running.");
        }

        await session.EndPartAsync(index, _session.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// The Processes window's Terminate Process and Detach Process (#547): the program at <paramref name="index"/> of
    /// <see cref="Processes"/> alone, the others going on. In a session of independent programs it ends (or is detached
    /// from) by itself, and the session ends with its last program; in another session the program is the session's,
    /// which ends (Stop, or Detach All when every program can be left running).
    /// </summary>
    public async Task EndProcessAsync(int index, bool detach)
    {
        DebugProcess? process;
        lock (_gate)
        {
            process = index >= 0 && index < _processes.Count ? _processes[index] : null;
        }

        if (process is null || process.Ended || (detach && !process.CanDetach))
        {
            return;
        }

        if (_adapter is not CompoundDebugAdapter { Independent: true } session)
        {
            await (detach ? DetachAsync() : StopAsync()).ConfigureAwait(false);
            return;
        }

        // A program netcoredbg attached to in the terminal or a console window: its disconnect only detaches, so it is
        // ended here (as KillTerminalPrograms does), or, detached from, left out of the session's Stop.
        var held = false;
        if (process.Id is { } pid)
        {
            lock (_gate)
            {
                held = _terminalProcesses.Remove(pid);
            }
        }

        // Not the session's token: ending its last program ends the session, which cancels it (Linux smoke, run 45670700961).
        await session.EndPartAsync(index, CancellationToken.None, terminateDebuggee: !detach).ConfigureAwait(false);
        if (!detach && held && process.Id is { } ended)
        {
            KillProgram(ended);
        }
    }

    /// <summary>
    /// Restarts one program of the running multi-program session (M63): the program at <paramref name="index"/> ends and
    /// <paramref name="launch"/> joins in its stead, as <see cref="AddLaunch"/> adds it (a new row of
    /// <see cref="Processes"/>); the session is held open meanwhile, even when that program was its only one.
    /// </summary>
    public async Task<(int Index, Task<bool> Joined)> RestartProgramAsync(int index, DebugLaunch launch, CancellationToken cancellationToken)
    {
        if (_adapter is not CompoundDebugAdapter { Independent: true } session)
        {
            throw new InvalidOperationException("No multi-program debug session is running.");
        }

        session.Reserve(1);
        try
        {
            await session.EndPartAsync(index, _session.Token).ConfigureAwait(false);
            var added = AddLaunch(launch, cancellationToken);
            _ = added.Joined.ContinueWith(_ => session.ReleaseAsync(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
            return added;
        }
        catch
        {
            await session.ReleaseAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>An added program's start (<see cref="AddLaunch"/>): false, with the program ended, when it fails.</summary>
    private async Task<bool> JoinAddedAsync(CompoundDebugAdapter session, LaunchPart part, CancellationToken sessionToken, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, sessionToken);
        try
        {
            await JoinAsync(session, part, linked.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException or OperationCanceledException)
        {
            UpdateProcess(part.Index, p => p with { Ended = true });
            Output?.Invoke(this, DebugOutput.Diagnostic($"[{part.Name}] Could not start: {ex.Message}\n"));
            return false;
        }
    }

    /// <summary>
    /// A program of a launch: how its adapter starts, how it starts the program, what runs once the session is
    /// configured, and what else a start that is made again undoes (a program held in the terminal).
    /// </summary>
    private sealed record LaunchPart(
        string Name,
        int Index,
        DebugProcess Process,
        Func<CancellationToken, Task<IDebugAdapter>> CreateAsync,
        Func<IDebugAdapter, Task> StartAsync,
        Func<Task>? ConfiguredAsync = null,
        Action? Abandon = null);

    /// <summary>
    /// A program joins the running multi-program session. With several programs starting on a loaded machine, the later
    /// one's runtime can take longer than netcoredbg's 5 seconds too: as for the session's first program, one that still
    /// runs gets more time (<see cref="DebugAdapter.ConfigurationDoneAsync"/>), and a start netcoredbg gave up on
    /// otherwise (<see cref="IsStartupTimeout"/>) is made again in its place.
    /// </summary>
    private async Task JoinAsync(CompoundDebugAdapter session, LaunchPart part, CancellationToken cancellationToken)
    {
        // Under its index in Processes: the session reports its process and exit by it (PartChanged). The session's own
        // numbering follows the order the adapters started, which isn't the order of Processes when programs are added
        // at once and the later one's netcoredbg starts first, or when an earlier one's netcoredbg didn't start.
        await session.AddAsync(part.Name, part.CreateAsync, part.StartAsync, (adapter, ex, attempt) => StartPartAgainAsync(part, adapter, ex, attempt, cancellationToken), part.Index, cancellationToken).ConfigureAwait(false);
        if (part.ConfiguredAsync is { } configured)
        {
            await configured().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether a program's failed start is made again. A start netcoredbg timed out on is undone either way (its adapter
    /// ended with its program, see <see cref="KillWithProgram"/>), and made again unless it was the last attempt.
    /// </summary>
    private async Task<bool> StartPartAgainAsync(LaunchPart part, IDebugAdapter adapter, Exception ex, int attempt, CancellationToken cancellationToken)
    {
        if (!IsStartupTimeout(ex, LocalAdapter(adapter) is not null) || cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        if (!KillWithProgram(adapter))
        {
            await adapter.DisconnectAsync(terminateDebuggee: true, CancellationToken.None).ConfigureAwait(false);
        }

        part.Abandon?.Invoke();
        if (attempt >= StartupAttempts)
        {
            return false;
        }

        UpdateProcess(part.Index, p => p with { Id = null });
        Output?.Invoke(this, DebugOutput.Diagnostic($"[{part.Name}] {StartingAgain(attempt)}"));
        return true;
    }

    private LaunchPart Part(DebugLaunch launch, int index, CancellationToken cancellationToken)
    {
        var part = CreatePart(launch, index, cancellationToken);
        return launch.Project is null ? part : part with { Process = part.Process with { Project = launch.Project } };
    }

    private LaunchPart CreatePart(DebugLaunch launch, int index, CancellationToken cancellationToken)
    {
        if (launch.Remote is null && IsDesktopClrProgram(launch.Plan.FileName))
        {
            // A .NET Framework program (M43b, ADR 0076): the desktop-CLR adapter starts it, in a console window of its
            // own or with the Debug Console (the terminal's held start needs CoreCLR's startup hooks).
            var window = launch.Console == DebugConsoleKind.Window;
            if (launch.Console == DebugConsoleKind.Terminal)
            {
                Output?.Invoke(this, DebugOutput.Diagnostic("The integrated terminal isn't available for .NET Framework programs under the debugger: the program's console is the Debug Console.\n"));
            }

            return new LaunchPart(
                launch.Name,
                index,
                new DebugProcess(launch.Name, null, window ? DebugProcess.ConsoleWindow : DebugProcess.Launched, null),
                async ct => await StartDesktopClrAdapterAsync(ct, Is32BitDesktopClrProgram(launch.Plan.FileName)).ConfigureAwait(false),
                adapter => ((DebugAdapter)adapter).LaunchAsync(DesktopClrArguments(launch.Plan, window) with { StopAtEntry = launch.StopAtEntry }, DapJsonContext.Default.NetFxDebugArguments, cancellationToken));
        }

        if (launch.Remote is { } remote)
        {
            return new LaunchPart(
                launch.Name,
                index,
                new DebugProcess(launch.Name, null, DebugProcess.Launched, remote.Target),
                async ct => await StartRemoteAdapterAsync(remote.Adapter, remote.Map, ct, remote.LocalBuild).ConfigureAwait(false),
                adapter => remote.Adapter.IsCodalus
                    ? ((PathMappingDebugAdapter)adapter).Inner.LaunchAsync(RemoteCoreClrArguments(remote.Arguments) with { StopAtEntry = launch.StopAtEntry }, DapJsonContext.Default.NetFxDebugArguments, cancellationToken)
                    : ((PathMappingDebugAdapter)adapter).Inner.LaunchAsync(remote.Arguments with { JustMyCode = JustMyCode, EnableStepFiltering = StepFiltering, StopAtEntry = launch.StopAtEntry }, DapJsonContext.Default.LaunchArguments, cancellationToken));
        }

        if (UseCodalusAdapter(launch.Plan))
        {
            // Codalus IDE's CoreCLR adapter (M54, ADR 0086): its launcher starts the program, with the Debug Console, or in
            // the integrated terminal or a console window (M54b), which the adapter asks this side to start it in. The
            // program stops on Main's first line there as anywhere, and needs no startup hook (ADR 0039's attach).
            var inWindow = launch.Console == DebugConsoleKind.Window;
            ITerminalLauncher? console = launch.Console switch
            {
                DebugConsoleKind.Terminal => Terminal,
                DebugConsoleKind.Window => ConsoleWindows,
                _ => null,
            };
            if (launch.Console is DebugConsoleKind.Terminal or DebugConsoleKind.Window && console is null)
            {
                Output?.Invoke(this, DebugOutput.Diagnostic((inWindow ? "A console window" : "The integrated terminal") + " isn't available here: the program's console is the Debug Console.\n"));
            }

            return new LaunchPart(
                launch.Name,
                index,
                new DebugProcess(launch.Name, null, console is null ? DebugProcess.Launched : inWindow ? DebugProcess.ConsoleWindow : DebugProcess.Terminal, null),
                async ct => await StartCoreClrAdapterAsync(ct, console, RunsAsX64OnAppleSilicon(launch.Plan)).ConfigureAwait(false),
                adapter => ((DebugAdapter)adapter).LaunchAsync(
                    CoreClrArguments(launch.Plan) with { Console = console is null ? null : inWindow ? "externalTerminal" : "integratedTerminal", StopAtEntry = launch.StopAtEntry },
                    DapJsonContext.Default.NetFxDebugArguments,
                    cancellationToken));
        }

        if (launch.Console is DebugConsoleKind.Terminal or DebugConsoleKind.Window)
        {
            var window = launch.Console == DebugConsoleKind.Window;

            // netcoredbg can't attach to a program held at startup on macOS (ADR 0039), where the shell gives it the Debug
            // Console: under the Codalus debugger, which starts programs in the terminal there, an x64 program it leaves
            // to netcoredbg uses the Debug Console too.
            if ((window ? ConsoleWindows : Terminal) is { } terminal && StartupHook is { } hook && !(OperatingSystem.IsMacOS() && !window && UsesCodalusAdapter))
            {
                if (launch.StopAtEntry)
                {
                    // netcoredbg's stopAtEntry is a launch's, and this program is attached to: a temporary breakpoint
                    // at its entry point's first line (from its PDB) stops it there instead, once.
                    if (EntryAssembly(launch.Plan) is { } entry && EntryPoints.FirstLine(entry) is var (document, line))
                    {
                        if (Breakpoints.At(document, line) is null)
                        {
                            Breakpoints.Set(new BreakpointSpec(document, line, Temporary: true));
                        }
                    }
                    else
                    {
                        Output?.Invoke(this, DebugOutput.Diagnostic($"[{launch.Name}] Its entry point's first line isn't in a portable PDB, so it runs to its first breakpoint.\n"));
                    }
                }

                HeldLaunch? held = null;
                return new LaunchPart(
                    launch.Name,
                    index,
                    new DebugProcess(launch.Name, null, window ? DebugProcess.ConsoleWindow : DebugProcess.Terminal, null),
                    async ct => await StartForPlanAsync(launch.Plan, ct).ConfigureAwait(false),
                    async adapter =>
                    {
                        held = await HeldLaunch.StartAsync(terminal, hook, launch.Plan, launch.Name, TerminalStartTimeout, cancellationToken).ConfigureAwait(false);
                        lock (_gate)
                        {
                            _terminalProcesses.Add(held.ProcessId);
                        }

                        UpdateProcess(index, p => p with { Id = held.ProcessId });
                        if (index == 0)
                        {
                            OnProcess(held.ProcessId);
                        }

                        await ((DebugAdapter)adapter).AttachAsync(new AttachArguments(held.ProcessId, JustMyCode, EnableStepFiltering: StepFiltering), cancellationToken).ConfigureAwait(false);
                    },
                    async () =>
                    {
                        // Once the program's own module is loaded, its breakpoints are bound: let it run.
                        await WaitForModuleAsync(EntryModule(launch.Plan), TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
                        held?.Release();
                    },
                    () =>
                    {
                        if (held is { } abandoned)
                        {
                            held = null;
                            lock (_gate)
                            {
                                _terminalProcesses.Remove(abandoned.ProcessId);
                            }

                            KillProgram(abandoned.ProcessId);
                        }
                    });
            }

            Output?.Invoke(this, DebugOutput.Diagnostic((window ? "A console window" : "The integrated terminal") + " isn't available here: the program's console is the Debug Console.\n"));
        }

        return new LaunchPart(
            launch.Name,
            index,
            new DebugProcess(launch.Name, null, DebugProcess.Launched, null),
            async ct => await StartForPlanAsync(launch.Plan, ct).ConfigureAwait(false),
            adapter => ((DebugAdapter)adapter).LaunchAsync(Arguments(launch.Plan) with { StopAtEntry = launch.StopAtEntry }, cancellationToken));
    }

    /// <summary>A program of an independent compound session started or ended: its index is its place in <see cref="Processes"/> (<see cref="JoinAsync"/>).</summary>
    private void OnPartChanged(object? sender, CompoundPartEvent e)
    {
        UpdateProcess(e.Index, p => e.Ended ? p with { Ended = true, ExitCode = e.ExitCode } : p with { Id = e.ProcessId ?? p.Id });
        if (e.ProcessId is { } pid && e.Index == 0)
        {
            OnProcess(pid);
        }
    }

    /// <summary>The name of the program's main module: <c>App.dll</c> for <c>dotnet exec App.dll</c>, <c>App.exe</c> and <c>App</c>.</summary>
    public static string EntryModule(LaunchPlan plan)
    {
        var program = Path.GetFileName(plan.FileName);
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            && plan.SplitArguments().FirstOrDefault(a => a.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) is { } dll)
        {
            return dll[(dll.LastIndexOfAny(['/', '\\']) + 1)..];
        }

        return program.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? program : Path.GetFileNameWithoutExtension(program) + ".dll";
    }

    private static string ProgramName(LaunchPlan plan) => Path.GetFileNameWithoutExtension(EntryModule(plan));

    /// <summary>The program's main assembly, by its full path: <c>dotnet exec</c>'s <c>.dll</c>, or the one next to its apphost; null when it isn't there.</summary>
    internal static string? EntryAssembly(LaunchPlan plan)
    {
        var program = Path.GetFileName(plan.FileName);
        string candidate;
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase)
            && plan.SplitArguments().FirstOrDefault(a => a.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) is { } dll)
        {
            candidate = Path.IsPathRooted(dll) || string.IsNullOrEmpty(plan.WorkingDirectory) ? dll : Path.Combine(plan.WorkingDirectory, dll);
        }
        else
        {
            candidate = plan.FileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? plan.FileName : Path.ChangeExtension(plan.FileName, ".dll");
        }

        return File.Exists(candidate) ? candidate : null;
    }

    /// <summary>Waits until a module named <paramref name="name"/> is loaded (or <paramref name="timeout"/> passes).</summary>
    private async Task WaitForModuleAsync(string name, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Check(object? sender, EventArgs e)
        {
            if (Modules.Any(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileName(m.Path), name, StringComparison.OrdinalIgnoreCase)))
            {
                loaded.TrySetResult();
            }
        }

        ModulesChanged += Check;
        try
        {
            Check(null, EventArgs.Empty);
            await loaded.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"{name} didn't load within {timeout.TotalSeconds:0} seconds; the program goes on, and early breakpoints may be missed.\n"));
        }
        finally
        {
            ModulesChanged -= Check;
        }
    }

    /// <summary>
    /// Starts <paramref name="plan"/> (a web server) under netcoredbg as the first adapter of a compound session
    /// (ADR 0027). Its page joins with <see cref="AddBrowserAsync"/> once the server listens.
    /// </summary>
    /// <returns>
    /// The group's index in <see cref="Processes"/> (#547): a web app's server and its page are one program of a session
    /// of independent programs, which it began (0) or joined; its page joins the group by it (<see cref="AddBrowserAsync"/>).
    /// </returns>
    /// <param name="stopAtEntry">Step Into New Instance (#547): the server stops at its entry point.</param>
    /// <param name="project">The server's project (<see cref="DebugProcess.Project"/>), when known.</param>
    public Task<int> LaunchCompoundAsync(LaunchPlan plan, CancellationToken cancellationToken, bool stopAtEntry = false, string? project = null)
    {
        var codalus = UseCodalusAdapter(plan);
        var name = ProgramName(plan);
        return StartOrJoinAsync(
            name,
            async ct => new CompoundDebugAdapter(await (codalus ? StartCoreClrAdapterAsync(ct, x64: RunsAsX64OnAppleSilicon(plan)) : plan.RunsAsX64 ? StartX64NetcoredbgAsync(ct, plan.Environment) : StartNetcoredbgAsync(ct, plan.Environment)).ConfigureAwait(false), "Server", slots: CompoundDebugAdapter.GroupSlots),
            adapter => codalus
                ? ((DebugAdapter)adapter.Primary).LaunchAsync(CoreClrArguments(plan) with { StopAtEntry = stopAtEntry }, DapJsonContext.Default.NetFxDebugArguments, cancellationToken)
                : ((DebugAdapter)adapter.Primary).LaunchAsync(Arguments(plan) with { StopAtEntry = stopAtEntry }, cancellationToken),
            attached: false,
            new DebugProcess(name, null, DebugProcess.Launched, null) { Project = project },
            cancellationToken);
    }

    /// <summary>
    /// Attaches to <paramref name="processId"/>, a Blazor Web App's server that <c>dotnet watch</c> started (#75), as the
    /// first adapter of a compound session its page joins (<see cref="AddBrowserAsync"/>). The session owns the server as
    /// a launch does: Stop ends it and Restart is allowed (not <see cref="IsAttached"/>). Its start fails as an attach
    /// does: it detaches, never ends the server, and starts again only while the server runs.
    /// </summary>
    public async Task AttachOwnedCompoundAsync(int processId, string name, LaunchPlan plan, CancellationToken cancellationToken)
    {
        var codalus = UseCodalusAdapter(plan);
        await StartOrJoinAsync(
            name,
            async ct => new CompoundDebugAdapter(await (codalus ? StartCoreClrAdapterAsync(ct, x64: RunsAsX64OnAppleSilicon(plan)) : plan.RunsAsX64 ? StartX64NetcoredbgAsync(ct, plan.Environment) : StartNetcoredbgAsync(ct, plan.Environment)).ConfigureAwait(false), "Server", slots: CompoundDebugAdapter.GroupSlots),
            adapter => codalus
                ? ((DebugAdapter)adapter.Primary).AttachAsync(CoreClrAttach(processId), DapJsonContext.Default.NetFxDebugArguments, cancellationToken)
                : ((DebugAdapter)adapter.Primary).AttachAsync(new AttachArguments(processId, JustMyCode, EnableStepFiltering: StepFiltering), cancellationToken),
            attached: true,
            new DebugProcess(name, processId, DebugProcess.Launched, null),
            cancellationToken,
            owned: true).ConfigureAwait(false);
        OnProcess(processId);
    }

    /// <summary>
    /// Leaves the server of an owned compound session (<see cref="AttachOwnedCompoundAsync"/>) running and ends the session:
    /// the page's browser closes. <c>dotnet watch</c> is about to restart the server for an edit, and a server held by the
    /// debugger would outlive the restart on Linux and macOS, keeping its port (#75). Completes when the session ended.
    /// </summary>
    public async Task ReleaseOwnedServerAsync()
    {
        if (_adapter is not { } session || Group(null) is not { } compound)
        {
            await _ended.Task.ConfigureAwait(false);
            return;
        }

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await PrepareDetachAsync(session).ConfigureAwait(false);
        var prepared = watch.Elapsed;
        await compound.DetachPrimaryAsync(CancellationToken.None).ConfigureAwait(false);
        var detached = watch.Elapsed;
        await EndAsync(session).ConfigureAwait(false);
        if (watch.Elapsed > TimeSpan.FromSeconds(2))
        {
            // Where a release that waited went (dotnet watch's restart followed late, or never: CI run 40920415026).
            Output?.Invoke(this, DebugOutput.Diagnostic(string.Create(CultureInfo.InvariantCulture,
                $"Releasing the server took {watch.Elapsed.TotalSeconds:0.0} s: preparing {prepared.TotalSeconds:0.0} s, detaching {(detached - prepared).TotalSeconds:0.0} s, ending the session {(watch.Elapsed - detached).TotalSeconds:0.0} s.\n")));
        }
    }

    /// <summary>
    /// Keeps <paramref name="paths"/>' breakpoints out of a compound session's server (#75: the server runs the code it
    /// started with); they still bind in the page, or show <paramref name="reason"/>. Until the session ends.
    /// </summary>
    public async Task ExcludeFromServerAsync(IReadOnlyList<string> paths, string reason)
    {
        if (Group(null) is not { } compound)
        {
            return;
        }

        foreach (var path in paths)
        {
            compound.ExcludeFromPart(0, path, reason);
        }

        foreach (var path in paths.Where(p => Breakpoints.Files.Contains(p, StringComparer.OrdinalIgnoreCase)))
        {
            await SyncBreakpointsAsync(path).ConfigureAwait(false);
        }
    }

    /// <summary>Whether the session is a compound one that a browser can join.</summary>
    public bool IsCompound => _adapter is CompoundDebugAdapter;

    /// <summary>
    /// A web app's server and its page (ADR 0027): the program at <paramref name="index"/> of a session of programs, or
    /// its first when null (F5's), or the whole session as before 1.1; null when there is none.
    /// </summary>
    private CompoundDebugAdapter? Group(int? index) => _adapter switch
    {
        CompoundDebugAdapter { Independent: true } programs => programs.AdapterOf(index ?? 0) as CompoundDebugAdapter is { Independent: false } web ? web : null,
        CompoundDebugAdapter { Independent: false } web when index is null or 0 => web,
        _ => null,
    };

    /// <summary>
    /// Whether a program can join the running session (<see cref="AddLaunch"/>): a session of independent programs
    /// (one project's F5, multiple startup projects, an AppHost's, compose's) with room for another.
    /// </summary>
    public bool CanAddLaunch
    {
        get
        {
            lock (_gate)
            {
                return _adapter is CompoundDebugAdapter { Independent: true } && _processes.Count < CompoundDebugAdapter.MaxParts;
            }
        }
    }

    /// <summary>
    /// The browser joins the running compound session: <paramref name="start"/> starts vscode-js-debug, which opens
    /// the page with <paramref name="arguments"/>. The session's breakpoints bind in both. Closing the browser ends
    /// the session, as in a browser-only one.
    /// </summary>
    /// <param name="group">The web app's group (<see cref="LaunchCompoundAsync"/>'s index); null for the session's first.</param>
    public async Task AddBrowserAsync(Func<CancellationToken, Task<JsDebugAdapter>> start, BrowserLaunchArguments arguments, CancellationToken cancellationToken, int? group = null)
    {
        if (Group(group) is not { } compound)
        {
            throw new InvalidOperationException("No debug session that a browser can join is running.");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
        var browser = await start(linked.Token).ConfigureAwait(false);
        try
        {
            await compound.AddAsync(browser, "Browser", adapter => ((JsDebugAdapter)adapter).LaunchAsync(arguments, linked.Token), linked.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException)
        {
            throw new InvalidOperationException(ex.Message, ex);
        }
    }

    /// <summary>Starts <paramref name="program"/> with arguments that are already split (no command-line parsing).</summary>
    public Task LaunchAsync(string program, IReadOnlyList<string> arguments, string workingDirectory, IReadOnlyDictionary<string, string> environment, CancellationToken cancellationToken) =>
        LaunchAsync(new LaunchPlan(program, string.Empty, workingDirectory, environment, null) { ArgumentList = arguments }, cancellationToken);

    /// <summary>
    /// Attaches to process <paramref name="processId"/>: here, or with <paramref name="remote"/> on another machine
    /// (M14c: over SSH, in a container or a WSL distribution) through netcoredbg there.
    /// </summary>
    /// <returns>Its index in <see cref="Processes"/>: it joined the running session (#547), or began one (0).</returns>
    public async Task<int> AttachAsync(int processId, CancellationToken cancellationToken, RemoteAttach? remote = null, string? name = null)
    {
        var process = new DebugProcess(name ?? ProcessName(processId), processId, DebugProcess.Attached, remote?.Target);
        int index;
        if (remote is null && IsDesktopClrProcess(processId))
        {
            // A .NET Framework process (M43b): the desktop-CLR adapter attaches.
            index = await StartOrJoinAsync(
                process.Name,
                ct => StartDesktopClrAdapterAsync(ct, Is32BitDesktopClrProcess(processId)),
                adapter => adapter.AttachAsync(new NetFxDebugArguments(ProcessId: processId, JustMyCode: JustMyCode, EnableStepFiltering: StepFiltering, Request: "attach", ClientViews: CollectionViews.ViewedTypes, Symbols: Symbols?.Invoke()), DapJsonContext.Default.NetFxDebugArguments, cancellationToken),
                attached: true,
                process,
                cancellationToken).ConfigureAwait(false);
        }
        else if (remote is null && UseCodalusAdapter(processId))
        {
            // Codalus IDE's CoreCLR adapter (M54, ADR 0086).
            index = await StartOrJoinAsync(
                process.Name,
                ct => StartCoreClrAdapterAsync(ct, x64: IsX64ProcessOnArm64Mac(processId)),
                adapter => adapter.AttachAsync(CoreClrAttach(processId), DapJsonContext.Default.NetFxDebugArguments, cancellationToken),
                attached: true,
                process,
                cancellationToken).ConfigureAwait(false);
        }
        else if (remote is null)
        {
            index = await StartOrJoinAsync(process.Name, ct => StartNetcoredbgAsync(ct), adapter => adapter.AttachAsync(new AttachArguments(processId, JustMyCode, EnableStepFiltering: StepFiltering), cancellationToken), attached: true, process, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            index = await StartOrJoinAsync(
                process.Name,
                ct => StartRemoteAdapterAsync(remote.Adapter, remote.Map, ct),
                adapter => remote.Adapter.IsCodalus
                    ? adapter.Inner.AttachAsync(CoreClrAttach(processId) with { SourcesOnClient = true }, DapJsonContext.Default.NetFxDebugArguments, cancellationToken)
                    : adapter.Inner.AttachAsync(new AttachArguments(processId, JustMyCode, EnableStepFiltering: StepFiltering), cancellationToken),
                attached: true,
                process,
                cancellationToken).ConfigureAwait(false);
        }

        if (index == 0)
        {
            OnProcess(processId); // the session's first program (a joining one's process is its row's)
        }

        return index;
    }

    private static string ProcessName(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return processId.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// Debugs a page in a browser through vscode-js-debug (ADR 0026): <paramref name="start"/> starts the adapter,
    /// which launches the browser with <paramref name="arguments"/>. Stopping the session closes the browser.
    /// </summary>
    /// <returns>The page's index in <see cref="Processes"/>: it joined the running session (#547), or began one (0).</returns>
    public Task<int> LaunchBrowserAsync(Func<CancellationToken, Task<JsDebugAdapter>> start, BrowserLaunchArguments arguments, CancellationToken cancellationToken) =>
        StartOrJoinAsync("Browser", start, adapter => adapter.LaunchAsync(arguments, cancellationToken), attached: false, new DebugProcess("Browser", null, DebugProcess.Launched, null), cancellationToken);

    /// <summary>
    /// Starts one program of any kind (#547, ADR 0109): in the running session of independent programs as one more
    /// (<see cref="CanAddLaunch"/>), or in a session of its own that others can join, which looks like a one-program
    /// session until one does. <paramref name="process"/> is its row of <see cref="Processes"/>. Throws when it can't
    /// start; joining, the session goes on without it.
    /// </summary>
    /// <returns>Its index in <see cref="Processes"/>.</returns>
    private async Task<int> StartOrJoinAsync<TAdapter>(
        string name,
        Func<CancellationToken, Task<TAdapter>> create,
        Func<TAdapter, Task> start,
        bool attached,
        DebugProcess process,
        CancellationToken cancellationToken,
        Func<Task>? configured = null,
        bool owned = false)
        where TAdapter : class, IDebugAdapter
    {
        if (CanAddLaunch && _adapter is CompoundDebugAdapter { Independent: true } session)
        {
            int index;
            lock (_gate)
            {
                index = _processes.Count;
                _processes.Add(process);
            }

            ProcessesChanged?.Invoke(this, EventArgs.Empty);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
            try
            {
                await session.AddAsync(name, async ct => await create(ct).ConfigureAwait(false), adapter => start((TAdapter)adapter), static (_, _, _) => Task.FromResult(false), index, linked.Token, attached && !owned).ConfigureAwait(false);
                if (configured is not null)
                {
                    await configured().ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is DapException or DapConnectionLostException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException or OperationCanceledException)
            {
                UpdateProcess(index, p => p with { Ended = true });
                throw new InvalidOperationException(ex.Message, ex);
            }

            return index;
        }

        await StartAsync(
            async ct => new CompoundDebugAdapter(await create(ct).ConfigureAwait(false), name, independent: true, attached: attached && !owned)
            {
                BreakAllOnStop = BreakAllProcesses?.Invoke() ?? true,
                NamesSoleProgram = false,
            },
            session => start((TAdapter)session.Primary),
            attached,
            [process],
            cancellationToken,
            configured,
            owned).ConfigureAwait(false);
        return 0;
    }

    /// <summary>The debuggee's process id: completes when the adapter reports it; cancelled when the session ends first.</summary>
    public Task<int> WaitForProcessIdAsync(CancellationToken cancellationToken) => _process.Task.WaitAsync(cancellationToken);

    private void OnProcess(int processId)
    {
        ProcessId = processId;
        _process.TrySetResult(processId);
        UpdateProcess(0, p => p.Id is null ? p with { Id = processId } : p);
    }

    /// <summary>The netcoredbg a plan needs: the x64 one for a program that runs as x64 on Arm64 (M33), else the regular one.</summary>
    private Task<DebugAdapter> StartForPlanAsync(LaunchPlan plan, CancellationToken cancellationToken) =>
        plan.RunsAsX64 || DebugAdapterLocator.RunsAsX64OnArm64Mac(plan.FileName) ? StartX64NetcoredbgAsync(cancellationToken, plan.Environment) : StartNetcoredbgAsync(cancellationToken, plan.Environment);

    private Task<DebugAdapter> StartNetcoredbgAsync(CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? debuggee = null)
    {
        var path = _resolveAdapter() ?? throw new InvalidOperationException(
            "The debugger (netcoredbg) was not found. Install it next to Codalus IDE (debugger/), set CODALUS_NETCOREDBG, or run eng/get-netcoredbg.sh in a source checkout.");
        return DebugAdapter.StartAsync(path, cancellationToken, AdapterEnvironment(debuggee));
    }

    /// <summary>
    /// The x64 netcoredbg, under Rosetta 2 (or the Windows emulator): a debugger debugs processes of its own architecture,
    /// and frameworks without an Arm64 runtime run as x64 (M33, ADR 0030).
    /// </summary>
    private Task<DebugAdapter> StartX64NetcoredbgAsync(CancellationToken cancellationToken, IReadOnlyDictionary<string, string>? debuggee = null)
    {
        var path = _resolveX64Adapter() ?? throw new InvalidOperationException(
            "This program runs as x64, which needs the x64 debugger (netcoredbg). Install it next to Codalus IDE (debugger/x64/), set "
            + DebugAdapterLocator.X64EnvironmentVariable + ", or run eng/get-netcoredbg.sh --x64 in a source checkout.");
        return DebugAdapter.StartAsync(path, cancellationToken, AdapterEnvironment(debuggee));
    }

    private static IReadOnlyDictionary<string, string> AdapterEnvironment(IReadOnlyDictionary<string, string>? debuggee) =>
        AdapterEnvironment(debuggee, DotnetFrameworks.CurrentOs, Environment.GetEnvironmentVariable, RuntimeSelection.SystemIcuMajor);

    /// <summary>
    /// What netcoredbg's own process needs on Linux (M33, ADR 0030): it reads symbols with managed code that it runs on
    /// the debuggee's runtime, in its own process, so .NET Core 2.x to 3.1 need the system's ICU there as in the program
    /// (<c>CLR_ICU_VERSION_OVERRIDE</c>), or the debugger stops at the program's start. The launch's choice wins
    /// (the override, or invariant globalization); otherwise the system's ICU, which newer runtimes use anyway, so an
    /// attach to an old program works too. Empty elsewhere.
    /// </summary>
    public static IReadOnlyDictionary<string, string> AdapterEnvironment(IReadOnlyDictionary<string, string>? debuggee, System.Runtime.InteropServices.OSPlatform os, Func<string, string?> getEnvironmentVariable, Func<int?> icuMajor)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        if (os != System.Runtime.InteropServices.OSPlatform.Linux)
        {
            return environment;
        }

        foreach (var name in (string[])[RuntimeSelection.IcuOverride, RuntimeSelection.Invariant])
        {
            if (debuggee is not null && debuggee.TryGetValue(name, out var value))
            {
                environment[name] = value;
            }
        }

        if (environment.Count == 0 && string.IsNullOrEmpty(getEnvironmentVariable(RuntimeSelection.IcuOverride))
            && string.IsNullOrEmpty(getEnvironmentVariable(RuntimeSelection.Invariant)) && icuMajor() is { } icu)
        {
            environment[RuntimeSelection.IcuOverride] = icu.ToString(CultureInfo.InvariantCulture);
        }

        return environment;
    }

    internal async Task StartAsync<TAdapter>(
        Func<CancellationToken, Task<TAdapter>> create,
        Func<TAdapter, Task> start,
        bool attached,
        IReadOnlyList<DebugProcess> processes,
        CancellationToken cancellationToken,
        Func<Task>? configured = null,
        bool owned = false)
        where TAdapter : class, IDebugAdapter
    {
        if (IsActive)
        {
            throw new InvalidOperationException("A debug session is already running.");
        }

        lock (_gate)
        {
            _processes.Clear();
            _processes.AddRange(processes);
            _terminalProcesses.Clear();
        }

        ProcessesChanged?.Invoke(this, EventArgs.Empty);
        SetState(DebugState.Starting);
        _session = new CancellationTokenSource();
        _ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _attached = attached && !owned;
        _stopRequested = false;
        _exitCode = 0;
        _exitReported = false;
        ProcessId = null;
        _process = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _hits.Clear();
            _adapterBreakpoints.Clear();
            _adapterFunctionBreakpoints.Clear();
            _runToIds.Clear();
            _hitLocations.Clear();
            _modules.Clear();
            ModulesUpdated();
            _runTo = null;
        }

        ModulesChanged?.Invoke(this, EventArgs.Empty);
        _resumedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var attempt = 1; ; attempt++)
        {
            if (await StartAttemptAsync(create, start, attached, processes, configured, lastAttempt: attempt == StartupAttempts, cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            Output?.Invoke(this, DebugOutput.Diagnostic(StartingAgain(attempt)));
        }
    }

    private static string StartingAgain(int attempt) =>
        $"The debugger didn't see the program's runtime start; starting again ({(attempt + 1).ToString(CultureInfo.InvariantCulture)} of {StartupAttempts.ToString(CultureInfo.InvariantCulture)}).\n";

    /// <summary>How many times a session starts when netcoredbg gives up waiting for the program's runtime (<see cref="IsStartupTimeout"/>).</summary>
    internal const int StartupAttempts = 3;

    /// <summary>
    /// Whether a failed start is made again: netcoredbg gave up on it (<see cref="DebugAdapter.IsStartupTimeout"/>),
    /// answering the request that carries the start (<c>configurationDone</c>, or a later <c>attach</c>) when the
    /// program's runtime didn't report within its 5 seconds, or with its command timeout when the start ran past its
    /// 15 seconds (it goes on starting). On a loaded machine both happen (the first Windows runs: a VSTest test host
    /// attached to, Visual Basic, F# and C# programs launched; PR #97's: the packaged WinUI app attached to). A program
    /// on this machine that still runs gets more time first (<see cref="DebugAdapter.ConfigurationDoneAsync"/>):
    /// netcoredbg debugs it once its runtime reports. Otherwise (the program ended before its runtime started, or
    /// netcoredbg couldn't take it up) it is ended (or detached from) and the session starts again; a program joining a
    /// multi-program session (a later startup project) starts again in its place.
    /// <para>
    /// For an adapter on another machine (not <paramref name="local"/>: an SSH, container or WSL transport) only the
    /// 5-second answer is: nothing here waits for its program, so after the command timeout a start made again would
    /// leave behind there the program netcoredbg is still starting, and wait out the 15 seconds again each time.
    /// </para>
    /// <para>
    /// The Codalus debugger's launch that ran past one of its 30-second start limits (<see cref="DebugAdapter.IsClrStartTimeout"/>)
    /// starts again too: it ended the program itself. A program's first start after its build can be that slow (on
    /// macOS, the first launch of a new executable is scanned; a review of 1.0 met it in a VM), and the next is quick.
    /// </para>
    /// </summary>
    /// <param name="local">The adapter runs on this machine (<see cref="LocalAdapter"/>).</param>
    internal static bool IsStartupTimeout(Exception ex, bool local) =>
        (DebugAdapter.IsStartupTimeout(ex) && (local || !DebugAdapter.IsCommandTimeout(ex))) || DebugAdapter.IsClrStartTimeout(ex);

    /// <summary>
    /// One start of the session: the adapter, the launch or attach, the configuration. False when netcoredbg timed out
    /// waiting for the runtime and it's worth starting again: the attempt is undone without ending the session.
    /// </summary>
    private async Task<bool> StartAttemptAsync<TAdapter>(
        Func<CancellationToken, Task<TAdapter>> create,
        Func<TAdapter, Task> start,
        bool attached,
        IReadOnlyList<DebugProcess> processes,
        Func<Task>? configured,
        bool lastAttempt,
        CancellationToken cancellationToken)
        where TAdapter : class, IDebugAdapter
    {
        TAdapter? adapter = null;
        Task? launching = null;
        var abandoned = new StrongBox<bool>();
        try
        {
            adapter = await create(cancellationToken).ConfigureAwait(false);
            // Its terminated event and its end end only its own session: each comes again after the first ends it (the
            // other one, or EndAsync's own dispose closing it), on the thread pool, and one that runs late, after the
            // next session started, ended that session as it started (the smoke sweep's Start Debugging right after a
            // session ran to its end, Linux CI run 41641994303).
            var started = adapter;
            adapter.EventReceived += e => Volatile.Read(ref abandoned.Value) ? Task.CompletedTask : OnEventAsync(e, started);
            adapter.Log += (_, line) => Output?.Invoke(this, DebugOutput.Diagnostic(line + "\n"));
            if (adapter is CompoundDebugAdapter programs)
            {
                // A line about one program goes to its view of the Debug Console (#648), as its output does.
                programs.ProgramLog += (_, log) => Output?.Invoke(this, DebugOutput.Diagnostic(log.Line + "\n") with { Program = log.Program });
            }

            _adapter = adapter;
            _ = adapter.Closed.ContinueWith(_ => Volatile.Read(ref abandoned.Value) ? Task.CompletedTask : EndAsync(started), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();

            // DAP's order: launch, and configure while it runs. Some adapters (js-debug) answer the launch only after
            // configurationDone.
            launching = start(adapter);
            await Task.WhenAny(launching, adapter.Initialized.WaitAsync(cancellationToken)).ConfigureAwait(false);
            if (launching.IsFaulted || launching.IsCanceled)
            {
                await launching.ConfigureAwait(false);
            }

            await adapter.Initialized.WaitAsync(cancellationToken).ConfigureAwait(false);
            foreach (var file in Breakpoints.Files)
            {
                await SendBreakpointsAsync(adapter, file, cancellationToken).ConfigureAwait(false);
            }

            if (Breakpoints.Functions.Count > 0)
            {
                await SendFunctionBreakpointsAsync(adapter, cancellationToken).ConfigureAwait(false);
            }

            var (filters, options) = ExceptionSettings.ToFilters();
            await adapter.SetExceptionBreakpointsAsync(filters, cancellationToken, options).ConfigureAwait(false);
            if (State == DebugState.Starting)
            {
                SetState(DebugState.Running);
            }

            await adapter.ConfigurationDoneAsync(cancellationToken).ConfigureAwait(false);
            await launching.ConfigureAwait(false);
            if (configured is not null)
            {
                await configured().ConfigureAwait(false);
            }

            return true;
        }
        catch (DapException ex) when (!lastAttempt && adapter is not null && IsStartupTimeout(ex, LocalAdapter(adapter) is not null) && !cancellationToken.IsCancellationRequested && CanStartAgain(attached, processes))
        {
            // Its events and its end are no longer the session's: the next attempt's adapter takes over.
            Volatile.Write(ref abandoned.Value, true);
            if (DebugAdapter.IsClrStartTimeout(ex))
            {
                // The Codalus debugger ended the program and says which limit it ran past (netcoredbg's answer says nothing).
                Output?.Invoke(this, DebugOutput.Diagnostic(ex.Message + "\n"));
            }

            _ = launching?.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            await AbandonAttemptAsync(adapter, attached, processes).ConfigureAwait(false);
            return false;
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            StartFailed?.Invoke(this, ex is DapException dap ? $"{dap.Command}: {dap.Message}" : $"{ex.GetType().Name}: {ex.Message}");
            if (adapter is not null)
            {
                if (attached || !IsStartupTimeout(ex, LocalAdapter(adapter) is not null) || !KillWithProgram(adapter))
                {
                    await adapter.DisconnectAsync(terminateDebuggee: !attached, CancellationToken.None).ConfigureAwait(false);
                }

                KillTerminalPrograms();
                await EndAsync().ConfigureAwait(false);
            }
            else
            {
                // The adapter didn't start (not installed, or it failed): there is no session to end.
                SetState(DebugState.Idle);
                _ended.TrySetResult();
            }

            throw ex is OperationCanceledException or InvalidOperationException ? ex : new InvalidOperationException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Whether a start that timed out can be made again: a launch can (its program is ended first); an attach only to a
    /// local process that is still there.
    /// </summary>
    private static bool CanStartAgain(bool attached, IReadOnlyList<DebugProcess> processes)
    {
        if (!attached)
        {
            return true;
        }

        if (processes is not [{ Id: { } processId, Target: null }])
        {
            return false;
        }

        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Undoes a start attempt without ending the session: the program ended (or detached from), its state cleared.</summary>
    private async Task AbandonAttemptAsync(IDebugAdapter adapter, bool attached, IReadOnlyList<DebugProcess> processes)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_adapter, adapter))
            {
                _adapter = null;
            }
        }

        if (attached || !KillWithProgram(adapter))
        {
            await adapter.DisconnectAsync(terminateDebuggee: !attached, CancellationToken.None).ConfigureAwait(false);
        }

        KillTerminalPrograms();
        await adapter.DisposeAsync().ConfigureAwait(false);

        SetState(DebugState.Starting);
        _exitCode = 0;
        _exitReported = false;
        ProcessId = null;
        _process = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _processes.Clear();
            _processes.AddRange(processes);
            _hits.Clear();
            _adapterBreakpoints.Clear();
            _adapterFunctionBreakpoints.Clear();
            _runToIds.Clear();
            _hitLocations.Clear();
            _modules.Clear();
            ModulesUpdated();
            _runTo = null;
        }

        Breakpoints.ClearStates();
        ProcessesChanged?.Invoke(this, EventArgs.Empty);
        ModulesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Ends a timed-out launch's local adapter with the program it started, instead of a <c>disconnect</c>, and says
    /// whether it did. netcoredbg's terminate only reaches a program whose runtime it saw start (its
    /// <c>TerminateProcess</c> returns early while unattached), so each abandoned start left its program running; on
    /// Windows one whose runtime had already signalled its start waits for the gone debugger forever (the runtime's
    /// <c>NotifyDebuggerOfStartup</c>), and on a loaded machine the leftovers compete with the next start. The program is
    /// the adapter's child: killing the adapter's process tree ends both. An adapter behind a path mapping is local
    /// when it has no transport (one on another machine always has).
    /// </summary>
    private static bool KillWithProgram(IDebugAdapter adapter)
    {
        if (LocalAdapter(adapter) is { } local)
        {
            local.Kill();
            return true;
        }

        return false;
    }

    /// <summary>
    /// The netcoredbg on this machine behind <paramref name="adapter"/> (a multi-program session's first program's,
    /// past a path mapping); null for one on another machine, which always has a transport, or another kind of adapter.
    /// </summary>
    private static DebugAdapter? LocalAdapter(IDebugAdapter adapter)
    {
        var inner = Innermost(adapter);
        return (inner is PathMappingDebugAdapter mapped ? mapped.Inner : inner) is DebugAdapter { Transport: null } local ? local : null;
    }

    /// <summary>The first program's own adapter: past a session of programs and a web app's group (#547), each's first.</summary>
    private static IDebugAdapter Innermost(IDebugAdapter adapter)
    {
        while (adapter is CompoundDebugAdapter compound)
        {
            adapter = compound.Primary;
        }

        return adapter;
    }

    /// <summary>Ends the session: terminates a launched program, detaches from an attached one.</summary>
    public async Task StopAsync()
    {
        _stopRequested = true;
        if (_adapter is not { } adapter)
        {
            // Ending already (the adapter reported it terminated): done when that is.
            await _ended.Task.ConfigureAwait(false);
            return;
        }

        // A session of programs (#547) ends each as it began: a launched one is ended, an attached one detached from.
        var programs = adapter is CompoundDebugAdapter { Independent: true };
        if (_attached || (programs && _processes.Any(p => p.Kind == DebugProcess.Attached && !p.Ended)))
        {
            await PrepareDetachAsync(adapter).ConfigureAwait(false);
        }

        // Only a program on this machine: behind a path mapping (WSL, a container) its process id is another system's.
        var launched = !_attached && Innermost(adapter) is DebugAdapter { Transport: null } ? ProcessId : null;
        await adapter.DisconnectAsync(terminateDebuggee: programs || !_attached, CancellationToken.None).ConfigureAwait(false);
        KillTerminalPrograms();
        if (launched is { } program)
        {
            await EndLaunchedProgramAsync(program).ConfigureAwait(false);
        }

        await EndAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Stop is done when the program it ended has: the next F5 then finds its port free. netcoredbg answered the
    /// disconnect with "exited" while the Blazor server it had launched still listened, and the next session's server,
    /// started 6 s later on the same port, failed with "address already in use" (Linux CI, the smoke test's
    /// blazor.compoundHotReload.netcoredbg, develop's dry run 44952519485). A program still running a few seconds after
    /// the debugger ended it is ended with its process tree, and the Debug Console says so.
    /// </summary>
    private async Task EndLaunchedProgramAsync(int processId)
    {
        if (await EndedWithinAsync(processId, TimeSpan.FromSeconds(5)).ConfigureAwait(false))
        {
            return;
        }

        Output?.Invoke(this, DebugOutput.Diagnostic($"The program (process {processId.ToString(CultureInfo.InvariantCulture)}) was still running 5 s after the debugger ended it: it is ended with the processes it started.\n"));
        KillProgram(processId);
        if (!await EndedWithinAsync(processId, TimeSpan.FromSeconds(10)).ConfigureAwait(false))
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"The program (process {processId.ToString(CultureInfo.InvariantCulture)}) is still running.\n"));
        }
    }

    private static async Task<bool> EndedWithinAsync(int processId, TimeSpan limit)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (WatchedServer.IsRunning(processId))
        {
            if (clock.Elapsed >= limit)
            {
                return false;
            }

            await Task.Delay(100).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>
    /// Before a detach from a stopped program (M14c): its breakpoints and exception filters are removed, and a trivial
    /// function evaluation runs on the stopped thread. netcoredbg 3.2.0 on Windows ends an apphost program
    /// (<c>App.exe</c>, not <c>dotnet App.dll</c>) with 0xC0000409 when it detaches while the program is stopped at a
    /// breakpoint, unless a function evaluation ran since the stop; resuming first instead races with the program's
    /// own debug events (0xC0000354). TODO(issue): report upstream (Samsung/netcoredbg).
    /// </summary>
    private async Task PrepareDetachAsync(IDebugAdapter adapter)
    {
        if (State != DebugState.Stopped)
        {
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            foreach (var file in Breakpoints.Files)
            {
                await adapter.SetBreakpointsAsync(file, [], timeout.Token).ConfigureAwait(false);
            }

            if (Breakpoints.Functions.Count > 0)
            {
                await adapter.SetFunctionBreakpointsAsync([], timeout.Token).ConfigureAwait(false);
            }

            await adapter.SetExceptionBreakpointsAsync([], timeout.Token).ConfigureAwait(false);

            await adapter.EvaluateAsync("System.Environment.ProcessId", SelectedFrame?.Id, "watch", timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"Preparing the detach: {ex.Message} (after {clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s)\n"));
        }
    }

    /// <summary>
    /// Stop ends programs launched in the terminal too: the debugger attached to them, so its disconnect may only
    /// detach. The terminal shows that they ended.
    /// </summary>
    private void KillTerminalPrograms()
    {
        List<int> programs;
        lock (_gate)
        {
            programs = [.. _terminalProcesses];
            _terminalProcesses.Clear();
        }

        ConsoleWindows?.CloseAll(); // as a classic IDE closes the console when debugging stops

        foreach (var pid in programs)
        {
            KillProgram(pid);
        }
    }

    /// <summary>Ends a program the session started in the terminal, with its child processes.</summary>
    private static void KillProgram(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            if (!process.HasExited)
            {
                ProcessTree.Kill(process);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException or NotSupportedException)
        {
            // Already gone.
        }
    }

    /// <summary>
    /// Detach All (M14b, M14c): ends the session and leaves the programs running, when each was attached to or
    /// launched in the terminal (<see cref="CanDetach"/>). A program launched with the Debug Console has netcoredbg's
    /// console, so it can't outlive the session: <see cref="StopAsync"/> ends it.
    /// </summary>
    public async Task DetachAsync()
    {
        _stopRequested = true;
        if (_adapter is not { } adapter || !CanDetach)
        {
            await StopAsync().ConfigureAwait(false);
            return;
        }

        lock (_gate)
        {
            _terminalProcesses.Clear(); // they go on
        }

        await PrepareDetachAsync(adapter).ConfigureAwait(false);
        await adapter.DisconnectAsync(terminateDebuggee: false, CancellationToken.None).ConfigureAwait(false);
        await EndAsync().ConfigureAwait(false);
    }

    private Task EndAsync() => EndAsync(null);

    /// <summary>
    /// Ends the session; with <paramref name="only"/>, only while that adapter's session runs. A release can outlast its
    /// session: when the server exits as the detach is prepared (the evaluate unanswered for its 10 seconds), its end
    /// ends the session, and the session that follows the next server can start before the release is done. Ending the
    /// current session then ended that one (macOS CI, run 40873591881).
    /// </summary>
    private async Task EndAsync(IDebugAdapter? only)
    {
        IDebugAdapter? adapter;
        lock (_gate)
        {
            if (only is not null && !ReferenceEquals(_adapter, only))
            {
                return; // that session ended already
            }

            adapter = _adapter;
            _adapter = null;
        }

        if (adapter is null)
        {
            await _ended.Task.ConfigureAwait(false);
            return;
        }

        // A launched program's session that ends without the adapter saying how the program exited reports exit code 0,
        // the initial one: so it says so, with what the adapter's process did. netcoredbg (Linux CI, PR #300's run
        // 41898116148) and Codalus IDE's adapter (Linux arm64 CI, run 41547730079) both went silent after the program's
        // end, without exited or terminated, and the session ended on the connection closing. Codalus IDE's adapter ended
        // its process before it had sent them (fixed: DapServer.SendEndAsync); TODO(issue): why netcoredbg did.
        if (!_exitReported && !_stopRequested && !_attached)
        {
            if (adapter.Closed.IsCompleted)
            {
                // How the adapter's process ended, once it has: the Codalus debugger's host ended with nothing in its log
                // (PR #561's run 45872761291), one thread left when the connection closed.
                await adapter.SettleAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }

            Output?.Invoke(this, DebugOutput.Diagnostic($"The debugger ended the session without reporting the program's exit code{(adapter.Closed.IsCompleted ? ", its connection closed" : string.Empty)} ({adapter.Describe()}).\n"));
        }

        await _session.CancelAsync().ConfigureAwait(false);
        await adapter.DisposeAsync().ConfigureAwait(false);
        foreach (var breakpoint in Breakpoints.All.Where(b => b.Enabled && Breakpoints.StateOf(b) is { Verified: false }))
        {
            var message = Breakpoints.StateOf(breakpoint)?.Message;
            Output?.Invoke(this, DebugOutput.Diagnostic($"The breakpoint at {breakpoint.Path}, line {breakpoint.Line.ToString(CultureInfo.InvariantCulture)} was never bound{(message is null ? "." : ": " + message)}\n"));
        }

        CurrentStop = null;
        Threads = [];
        Frames = [];
        SelectedFrame = null;
        SelectedThreadId = null;
        _runTo = null;
        _process.TrySetCanceled();
        Breakpoints.ClearStates();
        SetState(DebugState.Idle);
        Ended?.Invoke(this, _exitCode);
        _ended.TrySetResult();
    }

    private static TaskCompletionSource Completed()
    {
        var done = new TaskCompletionSource();
        done.SetResult();
        return done;
    }

    // ------------------------------------------------------------------ execution control

    private int CurrentThread => SelectedThreadId ?? CurrentStop?.ThreadId ?? (Threads.Count > 0 ? Threads[0].Id : (int?)null) ?? 0;

    public Task ContinueAsync() => ResumeAsync(a => a.ContinueAsync(CurrentThread, _session.Token));

    public Task StepOverAsync() => ResumeAsync(a => a.NextAsync(CurrentThread, _session.Token));

    public Task StepIntoAsync() => ResumeAsync(a => a.StepInAsync(CurrentThread, _session.Token));

    public Task StepOutAsync() => ResumeAsync(a => a.StepOutAsync(CurrentThread, _session.Token));

    public async Task PauseAsync()
    {
        if (_adapter is { } adapter && State == DebugState.Running)
        {
            await adapter.PauseAsync(0, _session.Token).ConfigureAwait(false);
        }
    }

    // ------------------------------------------------------------------ Set Next Statement, Step Into Specific, frozen threads (M58)

    /// <summary>The capabilities of the debugger the current thread belongs to; none while nothing is stopped.</summary>
    private Capabilities? StoppedCapabilities => State == DebugState.Stopped && _adapter is { } adapter ? adapter.CapabilitiesOf(CurrentThread) : null;

    /// <summary>Whether the stopped thread's debugger can move its next statement (the Codalus debugger; not netcoredbg).</summary>
    public bool CanSetNextStatement => StoppedCapabilities?.SupportsGotoTargetsRequest == true;

    /// <summary>Whether the stopped thread's debugger lists a line's calls to step into (the Codalus debugger).</summary>
    public bool CanStepIntoSpecific => StoppedCapabilities?.SupportsStepInTargetsRequest == true;

    /// <summary>Whether the session's debugger freezes threads (the Codalus debugger).</summary>
    public bool CanFreezeThreads => _adapter is { } adapter && State != DebugState.Idle && adapter.CapabilitiesOf(CurrentThread).SupportsFreezingThreads;

    /// <summary>
    /// Set Next Statement: moves the current thread's next statement to <paramref name="line"/> of <paramref name="path"/>
    /// without running anything in between; the stop that follows shows it there. Returns why it couldn't, or null.
    /// </summary>
    public async Task<string?> SetNextStatementAsync(string path, int line)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return Localizer.Get("msg.debugService.programIsntStopped", "The program isn't stopped.");
        }

        var thread = CurrentThread;
        if (!adapter.CapabilitiesOf(thread).SupportsGotoTargetsRequest)
        {
            return Localizer.Get("msg.debugService.cantSetNextStatement", "This debugger can't set the next statement.");
        }

        try
        {
            var targets = await adapter.GotoTargetsAsync(thread, path, line, _session.Token).ConfigureAwait(false);
            if (targets.Length == 0)
            {
                return Localizer.Get("msg.debugService.noCodeOnThatLine", "There's no code on that line.");
            }

            await adapter.GotoAsync(thread, targets[0].Id, _session.Token).ConfigureAwait(false);
            return null;
        }
        catch (DapException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is DapConnectionLostException or OperationCanceledException)
        {
            return Localizer.Get("msg.debugService.sessionEnded", "The debug session ended.");
        }
    }

    /// <summary>The calls of the rest of the current line, for Step Into Specific; none when the selected frame isn't its thread's innermost.</summary>
    public async Task<IReadOnlyList<StepInTarget>> StepInTargetsAsync()
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped || Frames.Count == 0 || !adapter.CapabilitiesOf(CurrentThread).SupportsStepInTargetsRequest)
        {
            return [];
        }

        try
        {
            return await adapter.StepInTargetsAsync(Frames[0].Id, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>Steps into one of <see cref="StepInTargetsAsync"/>'s calls: the line's other calls run without a stop.</summary>
    public Task StepIntoSpecificAsync(int targetId) => ResumeAsync(a => a.StepInAsync(CurrentThread, targetId, _session.Token));

    /// <summary>Freezes a thread (it doesn't run when the program runs on) or thaws it; <see cref="Threads"/> says which are.</summary>
    public async Task<string?> FreezeThreadAsync(int threadId, bool frozen)
    {
        if (_adapter is not { } adapter || State == DebugState.Idle)
        {
            return Localizer.Get("msg.debugService.noDebugSession", "There's no debug session.");
        }

        try
        {
            await adapter.FreezeThreadAsync(threadId, frozen, _session.Token).ConfigureAwait(false);
            Threads = [.. Threads.Select(t => t.Id == threadId ? t with { Frozen = frozen ? true : null } : t)];
            ThreadsChanged?.Invoke(this, EventArgs.Empty);
            return null;
        }
        catch (DapException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is DapConnectionLostException or OperationCanceledException)
        {
            return Localizer.Get("msg.debugService.sessionEnded", "The debug session ended.");
        }
    }

    /// <summary>
    /// Run to Cursor: continues until <paramref name="line"/> of <paramref name="path"/> is reached, through a hidden
    /// breakpoint there. Any other stop ends it, except that <paramref name="force"/> continues past other breakpoints.
    /// </summary>
    public async Task RunToCursorAsync(string path, int line, bool force = false)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return;
        }

        if (BeforeResume is { } before && (!await before(_session.Token).ConfigureAwait(false) || !ReferenceEquals(_adapter, adapter) || State != DebugState.Stopped))
        {
            return;
        }

        _runTo = new RunTarget(new BreakpointLocation(path, line), force);
        try
        {
            await SendBreakpointsAsync(adapter, path, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            _runTo = null;
            Output?.Invoke(this, DebugOutput.Diagnostic($"Run to Cursor failed: {ex.Message}\n"));
            return;
        }

        MarkRunning();
        await SendResumeAsync(adapter, a => a.ContinueAsync(CurrentThread, _session.Token)).ConfigureAwait(false);
    }

    /// <summary>Ends a Run to Cursor: removes its hidden breakpoint.</summary>
    private async Task EndRunToCursorAsync(IDebugAdapter adapter)
    {
        if (_runTo is not { } target)
        {
            return;
        }

        _runTo = null;
        try
        {
            await SendBreakpointsAsync(adapter, target.Location.Path, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"Breakpoints could not be set: {ex.Message}\n"));
        }
    }

    /// <summary>
    /// Runs before Continue, a step or Run to Cursor lets a stopped program go on: Hot Reload while debugging (M55)
    /// applies the edits made while stopped first. False keeps the program stopped (the user chose to restart).
    /// </summary>
    public Func<CancellationToken, Task<bool>>? BeforeResume { get; set; }

    /// <summary>
    /// Files whose breakpoints the debug adapter doesn't bind (M64b: XAML, whose breakpoints the live agent binds):
    /// they are never sent to it, and their states are someone else's to set.
    /// </summary>
    public Func<string, bool>? ExternalBreakpointFiles { get; set; }

    /// <summary>Explains the stops that the IDE's own code in the program makes (M64b: XAML breakpoints).</summary>
    public IStopExplainer? StopExplainer { get; set; }

    private bool IsExternalBreakpointFile(string path) => ExternalBreakpointFiles is { } external && external(path);

    /// <summary>
    /// The session's Codalus debuggers (M54), which take edits while debugging (M55): a compound session can have several.
    /// One on another machine counts when its program runs this machine's build (a compose service in fast mode, M63:
    /// the build output is mounted into the container, so the modules are the ones the language host compiled).
    /// </summary>
    public IReadOnlyList<DebugAdapter> CodalusAdapters => _adapter is { } adapter
        ? [.. adapter.Adapters.Select(a => a is PathMappingDebugAdapter { LocalBuild: true } remote ? remote.Inner : a).OfType<DebugAdapter>().Where(a => a.IsCodalus)]
        : [];

    private async Task ResumeAsync(Func<IDebugAdapter, Task> resume)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return;
        }

        if (BeforeResume is { } before && !await before(_session.Token).ConfigureAwait(false))
        {
            return;
        }

        if (!ReferenceEquals(_adapter, adapter) || State != DebugState.Stopped)
        {
            return; // the session ended or moved on while the edits were applied
        }

        MarkRunning();
        await SendResumeAsync(adapter, resume).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends a resume (a continue, a step). A session that ends before the adapter answers it had its program run to
    /// its end, so the resume did what it was asked: netcoredbg on macOS reported the program's end before its answer
    /// to the continue, the end cancelled the request still waiting for it, and Continue threw that cancellation to
    /// the command (DebugServiceTests, PR #518's run 45089886744).
    /// </summary>
    private static async Task SendResumeAsync(IDebugAdapter adapter, Func<IDebugAdapter, Task> resume)
    {
        try
        {
            await resume(adapter).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapConnectionLostException or OperationCanceledException)
        {
            // The session ended, and says so itself (its Ended, the Debug Console).
        }
    }

    private void MarkRunning()
    {
        Interlocked.Increment(ref _stops);
        _resumedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        CurrentStop = null;
        Frames = [];
        SelectedFrame = null;
        SetState(DebugState.Running);
    }

    // ------------------------------------------------------------------ inspection

    /// <summary>Shows another thread's frames (while stopped).</summary>
    public async Task SelectThreadAsync(int threadId)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return;
        }

        var frames = await adapter.StackTraceAsync(threadId, 200, _session.Token).ConfigureAwait(false);
        SelectedThreadId = threadId;
        Frames = frames.StackFrames;
        SelectedFrame = Frames.FirstOrDefault(f => f.Source?.Path is not null) ?? (Frames.Count > 0 ? Frames[0] : null);
        FrameChanged?.Invoke(this, EventArgs.Empty);
        RefreshPinnedTips();
    }

    /// <summary>
    /// Reads the selected thread's frames again while stopped, keeping the selected one by its place: after an edit was
    /// applied (M58), the frames in edited methods are shown where their statements are now.
    /// </summary>
    public async Task RefreshFramesAsync()
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped || SelectedThreadId is not { } threadId)
        {
            return;
        }

        var index = SelectedFrame is { } selected ? Frames.ToList().FindIndex(f => f.Id == selected.Id) : -1;
        try
        {
            var frames = await adapter.StackTraceAsync(threadId, 200, _session.Token).ConfigureAwait(false);
            if (State != DebugState.Stopped || SelectedThreadId != threadId)
            {
                return;
            }

            Frames = frames.StackFrames;
            SelectedFrame = index >= 0 && index < Frames.Count ? Frames[index] : Frames.FirstOrDefault(f => f.Source?.Path is not null) ?? (Frames.Count > 0 ? Frames[0] : null);
            FrameChanged?.Invoke(this, EventArgs.Empty);
            RefreshPinnedTips();
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or IOException or OperationCanceledException)
        {
            // The program went on or ended meanwhile.
        }
    }

    public void SelectFrame(StackFrame frame)
    {
        SelectedFrame = frame;
        FrameChanged?.Invoke(this, EventArgs.Empty);
        RefreshPinnedTips();
    }

    /// <summary>The pinned data tips' values in the selected frame (in the background).</summary>
    private void RefreshPinnedTips()
    {
        if (State == DebugState.Stopped && PinnedTips.All.Count > 0)
        {
            _ = PinnedTips.RefreshAsync((expression, cancellationToken) => EvaluateAsync(expression, "watch", cancellationToken), _session.Token);
        }
    }

    public async Task<IReadOnlyList<Scope>> ScopesAsync(StackFrame frame) =>
        _adapter is { } adapter ? await adapter.ScopesAsync(frame.Id, _session.Token).ConfigureAwait(false) : [];

    /// <summary>
    /// The debugger attributes (M14b): <c>[DebuggerDisplay]</c> and <c>[DebuggerBrowsable]</c> applied to variables and
    /// evaluations, from the companion host. Null: netcoredbg's values as they are.
    /// </summary>
    public DebuggerDisplays? Displays { get; set; }

    /// <summary>A reference's children: all of them, or <paramref name="page"/> of them (a long array's range, M56).</summary>
    public async Task<IReadOnlyList<Variable>> VariablesAsync(int variablesReference, VariablesPage? page = null)
    {
        if (_adapter is not { } adapter || variablesReference <= 0)
        {
            return [];
        }

        var token = _session.Token;
        var variables = page is null
            ? await adapter.VariablesAsync(variablesReference, token).ConfigureAwait(false)
            : await adapter.VariablesAsync(variablesReference, page, token).ConfigureAwait(false);
        return Displays is { } displays && State == DebugState.Stopped
            ? await displays.ApplyAsync(
                variablesReference,
                variables,
                ModulePaths(),
                async reference => await adapter.VariablesAsync(reference, token).ConfigureAwait(false),
                (expression, cancellationToken) => adapter.EvaluateAsync(expression, SelectedFrame?.Id, "watch", cancellationToken),
                token).ConfigureAwait(false)
            : variables;
    }

    private string[] ModulePaths() => [.. Modules.Select(m => m.Path).OfType<string>()];

    /// <summary>The values seen at the last stop, by evaluate name: what changed since is drawn in red (D44).</summary>
    public StopValues Values { get; } = new();

    /// <summary>Whether the adapter changes values (setVariable): the Mono engine doesn't.</summary>
    public bool CanSetValues => _adapter?.Capabilities.SupportsSetVariable ?? false;

    /// <summary>
    /// Whether a module (a path) is one of the solution's projects' outputs: the data tip lists the non-public members its
    /// code declares inline, and a library's under Non-Public members (D44). The shell sets it; netcoredbg sends no
    /// <c>isUserCode</c>, the .NET Framework engine does, and that wins.
    /// </summary>
    public Func<string?, bool> IsUserModule { get; set; } = _ => false;

    /// <summary>Whether <paramref name="path"/> is the solution's own code: the adapter's word for the module, else <see cref="IsUserModule"/>.</summary>
    public bool IsUserCode(string? path)
    {
        if (path is null)
        {
            return false;
        }

        int generation;
        IReadOnlyList<DebugModule> modules;
        lock (_gate)
        {
            if (_userCode.TryGetValue(path, out var known))
            {
                return known;
            }

            generation = _userCodeGeneration;
            modules = _moduleList ??= [.. _modules.Values.OrderBy(m => m.Order)];
        }

        var module = modules.FirstOrDefault(m => m.Path is { } p && SolutionService.PathComparer.Equals(p, path));
        var mine = module?.IsUserCode ?? IsUserModule(path);
        lock (_gate)
        {
            // Kept only if the modules and projects it was made from haven't changed meanwhile (asked off the UI thread).
            if (generation == _userCodeGeneration)
            {
                _userCode[path] = mine;
            }
        }

        return mine;
    }

    /// <summary>
    /// The member list of <paramref name="type"/> and its base types from the companion host (D44), or null without it
    /// (no companion, or a remote program whose modules aren't here).
    /// </summary>
    public async Task<IReadOnlyList<Codalus.Debugging.Companion.TypeMember>?> MembersAsync(string type, CancellationToken cancellationToken)
    {
        if (Displays is not { } displays || State != DebugState.Stopped || string.IsNullOrEmpty(type))
        {
            return null;
        }

        try
        {
            return (await displays.TypeInfoAsync(type, ModulePaths(), cancellationToken).ConfigureAwait(false))?.Members;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>Evaluates in the selected frame. <paramref name="context"/>: <c>watch</c>, <c>repl</c> or <c>hover</c>.</summary>
    public async Task<EvaluateResponse> EvaluateAsync(string expression, string context, CancellationToken cancellationToken = default)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            throw new InvalidOperationException("Expressions can be evaluated only while the program is stopped.");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
        var response = await adapter.EvaluateAsync(expression, SelectedFrame?.Id, context, linked.Token).ConfigureAwait(false);
        return Displays is { } displays
            ? await displays.ApplyAsync(expression, response, ModulePaths(), (member, token) => adapter.EvaluateAsync(member, SelectedFrame?.Id, "watch", token), linked.Token).ConfigureAwait(false)
            : response;
    }

    public async Task<SetVariableResponse> SetVariableAsync(int variablesReference, string name, string value)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            throw new InvalidOperationException("Variables can be changed only while the program is stopped.");
        }

        return await adapter.SetVariableAsync(variablesReference, name, value, _session.Token).ConfigureAwait(false);
    }

    /// <summary>Assigns a value to an expression (a watch, or a member by its evaluate name) in the selected frame.</summary>
    public async Task<SetExpressionResponse> SetExpressionAsync(string expression, string value)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            throw new InvalidOperationException("Values can be changed only while the program is stopped.");
        }

        return await adapter.SetExpressionAsync(expression, value, SelectedFrame?.Id, _session.Token).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ symbols (M58)

    /// <summary>
    /// Where the Codalus debugger looks for PDBs that aren't next to their modules (the shell reads it from the
    /// settings at each start): symbol paths, symbol servers and their cache. Null, or nothing listed: nowhere.
    /// </summary>
    public Func<Codalus.Debugging.Symbols.SymbolOptions?>? Symbols { get; set; }

    /// <summary>Whether the session's debugger looks symbols up on demand (the Codalus debugger).</summary>
    public bool CanLoadSymbols => _adapter is { } adapter && State != DebugState.Idle && adapter.Adapters.Any(a => a.Capabilities.SupportsSymbolLoading);

    /// <summary>
    /// Load Symbols: looks for a module's symbols in the symbol paths and on the symbol servers, whatever the module
    /// lists say; the module's status says what was found. Why it couldn't be asked, or null.
    /// </summary>
    public async Task<string?> LoadSymbolsAsync(string moduleId)
    {
        if (_adapter is not { } adapter || State == DebugState.Idle)
        {
            return Localizer.Get("msg.debugService.noDebugSession", "There's no debug session.");
        }

        try
        {
            return await adapter.LoadSymbolsAsync(moduleId, _session.Token).ConfigureAwait(false) ? null : Localizer.Get("msg.debugService.doesntLookSymbolsUp", "This debugger doesn't look symbols up (the Codalus debugger does).");
        }
        catch (DapException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is DapConnectionLostException or OperationCanceledException)
        {
            return Localizer.Get("msg.debugService.sessionEnded", "The debug session ended.");
        }
    }

    // ------------------------------------------------------------------ memory, machine code and registers (M58)

    /// <summary>Whether the stopped thread's debugger reads the program's memory (the Codalus debugger).</summary>
    public bool CanReadMemory => StoppedCapabilities?.SupportsReadMemoryRequest == true;

    /// <summary>Whether the stopped thread's debugger shows machine code and steps by instruction (the Codalus debugger, on x64 and arm64).</summary>
    public bool CanDisassemble => StoppedCapabilities?.SupportsDisassembleRequest == true;

    /// <summary>Whether the stopped thread's debugger shows a frame's registers.</summary>
    public bool CanShowRegisters => StoppedCapabilities?.SupportsRegisters == true;

    /// <summary>The program's memory: <paramref name="count"/> bytes from an address (<c>0x…</c>) plus <paramref name="offset"/>; null when it can't be asked.</summary>
    public async Task<ReadMemoryResponse?> ReadMemoryAsync(string reference, long offset, int count)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return null;
        }

        try
        {
            return await adapter.ReadMemoryAsync(CurrentThread, reference, offset, count, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Writes bytes into the program's memory; why it couldn't, or null.</summary>
    public async Task<string?> WriteMemoryAsync(string reference, long offset, byte[] data)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return Localizer.Get("msg.debugService.memoryOnlyWhileStopped", "Memory can be written only while the program is stopped.");
        }

        try
        {
            await adapter.WriteMemoryAsync(CurrentThread, reference, offset, data, _session.Token).ConfigureAwait(false);
            return null;
        }
        catch (DapException ex)
        {
            return ex.Message;
        }
        catch (Exception ex) when (ex is DapConnectionLostException or OperationCanceledException)
        {
            return Localizer.Get("msg.debugService.sessionEnded", "The debug session ended.");
        }
    }

    /// <summary>The machine instructions around an address: <paramref name="count"/> from the one there, moved by <paramref name="instructionOffset"/>.</summary>
    public async Task<IReadOnlyList<DisassembledInstruction>> DisassembleAsync(string reference, int instructionOffset, int count)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return [];
        }

        try
        {
            return await adapter.DisassembleAsync(CurrentThread, reference, instructionOffset, count, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>The selected frame's registers.</summary>
    public async Task<IReadOnlyList<RegisterValue>> RegistersAsync()
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped || SelectedFrame is not { } frame)
        {
            return [];
        }

        try
        {
            return await adapter.RegistersAsync(frame.Id, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            return [];
        }
    }

    /// <summary>Steps one machine instruction: over a call, or into it.</summary>
    public Task StepInstructionAsync(bool into) => ResumeAsync(a => a.StepInstructionAsync(CurrentThread, into, _session.Token));

    /// <summary>Whether the stopped thread's debugger gives objects IDs (the Codalus debugger, M58).</summary>
    public bool CanMakeObjectIds => StoppedCapabilities?.SupportsObjectIds == true;

    /// <summary>
    /// Make Object ID: the object <paramref name="expression"/> evaluates to in the selected frame gets a name
    /// (<c>$1</c>) that Watch, conditions and other expressions reach it by for the rest of the session. Returns the
    /// name, or why it couldn't be made.
    /// </summary>
    public async Task<(string? Name, string? Problem)> MakeObjectIdAsync(string expression)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return (null, Localizer.Get("msg.debugService.objectIdsOnlyWhileStopped", "Object IDs can be made only while the program is stopped."));
        }

        try
        {
            return (await adapter.MakeObjectIdAsync(expression, SelectedFrame?.Id, _session.Token).ConfigureAwait(false), null);
        }
        catch (DapException ex)
        {
            return (null, ex.Message);
        }
        catch (Exception ex) when (ex is DapConnectionLostException or OperationCanceledException)
        {
            return (null, Localizer.Get("msg.debugService.sessionEnded", "The debug session ended."));
        }
    }

    /// <summary>Lets go of an object ID (<c>$1</c>).</summary>
    public async Task DeleteObjectIdAsync(string name)
    {
        if (_adapter is not { } adapter || State == DebugState.Idle)
        {
            return;
        }

        try
        {
            await adapter.DeleteObjectIdAsync(name, SelectedFrame?.Id, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// Counts the stops and resumes: a loop over the threads (one request each, which the adapter answers one at a time)
    /// stops asking once the program has run on, and doesn't hold up the next stop's own requests behind its own (M56).
    /// </summary>
    private int _stops;

    /// <summary>Whether the program is still at the stop <paramref name="stop"/> counted, and the loop is still wanted.</summary>
    private bool IsStop(int stop, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested && State == DebugState.Stopped && stop == Volatile.Read(ref _stops);

    /// <summary>The top frame of each thread (for the Threads window), while stopped. Threads without frames are left out.</summary>
    public async Task<IReadOnlyDictionary<int, StackFrame>> TopFramesAsync(CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, StackFrame>();
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return result;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
        var stop = Volatile.Read(ref _stops);
        foreach (var thread in Threads)
        {
            if (!IsStop(stop, linked.Token))
            {
                break; // the program ran on: the next stop asks again
            }

            try
            {
                var frames = await adapter.StackTraceAsync(thread.Id, 1, linked.Token).ConfigureAwait(false);
                if (frames.StackFrames.Length > 0)
                {
                    result[thread.Id] = frames.StackFrames[0];
                }
            }
            catch (DapException)
            {
                // The thread is gone or has no managed frames.
            }
        }

        return result;
    }

    /// <summary>Every thread's stack, top frame first, up to <paramref name="levels"/> frames (Parallel Stacks and Parallel Watch, M14b).</summary>
    public async Task<IReadOnlyDictionary<int, IReadOnlyList<StackFrame>>> AllStacksAsync(int levels, CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, IReadOnlyList<StackFrame>>();
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            return result;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
        var stop = Volatile.Read(ref _stops);
        foreach (var thread in Threads)
        {
            if (!IsStop(stop, linked.Token))
            {
                break; // the program ran on: the next stop asks again
            }

            try
            {
                var frames = await adapter.StackTraceAsync(thread.Id, levels, linked.Token).ConfigureAwait(false);
                if (frames.StackFrames.Length > 0)
                {
                    result[thread.Id] = frames.StackFrames;
                }
            }
            catch (DapException)
            {
                // The thread is gone or has no managed frames.
            }
        }

        return result;
    }

    /// <summary>Evaluates in a given frame of any thread (Parallel Watch); the attributes apply as in Watch.</summary>
    public async Task<EvaluateResponse> EvaluateInFrameAsync(string expression, int frameId, CancellationToken cancellationToken)
    {
        if (_adapter is not { } adapter || State != DebugState.Stopped)
        {
            throw new InvalidOperationException("Expressions can be evaluated only while the program is stopped.");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _session.Token);
        var response = await adapter.EvaluateAsync(expression, frameId, "watch", linked.Token).ConfigureAwait(false);
        return Displays is { } displays
            ? await displays.ApplyAsync(expression, response, ModulePaths(), (member, token) => adapter.EvaluateAsync(member, frameId, "watch", token), linked.Token).ConfigureAwait(false)
            : response;
    }

    // ------------------------------------------------------------------ settings

    /// <summary>Sends <see cref="ExceptionSettings"/> to the running session (it also happens on every change).</summary>
    public async Task ApplyExceptionSettingsAsync()
    {
        if (_adapter is not { } adapter || State == DebugState.Starting)
        {
            return;
        }

        var (filters, options) = ExceptionSettings.ToFilters();
        try
        {
            await adapter.SetExceptionBreakpointsAsync(filters, _session.Token, options).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"Exception settings could not be applied: {ex.Message}\n"));
        }
    }

    // ------------------------------------------------------------------ breakpoints

    private async Task SyncBreakpointsAsync(string? path)
    {
        if (_adapter is not { } adapter || State == DebugState.Starting)
        {
            return;
        }

        try
        {
            foreach (var file in path is null ? Breakpoints.Files : [path])
            {
                await SendBreakpointsAsync(adapter, file, _session.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"Breakpoints could not be set: {ex.Message}\n"));
        }
    }

    private async Task SendBreakpointsAsync(IDebugAdapter adapter, string path, CancellationToken cancellationToken)
    {
        if (IsExternalBreakpointFile(path))
        {
            return; // bound elsewhere (XAML: the live agent)
        }

        var specs = Breakpoints.For(path).Where(b => b.Enabled).ToList();
        // With everything it does: an adapter that applies hit counts, messages, filters and dependencies itself (the
        // Codalus debugger, M58) takes them, and the others drop them (netcoredbg, the browser's) and stop at every hit.
        var sent = specs.Select(b => new SourceBreakpoint(b.Line, Condition: b.Condition, HitCondition: b.HitCondition, LogMessage: b.LogMessage, Filter: b.Filter,
            DependsOn: b.DependsOn is { } dependency ? new BreakpointDependency(dependency.Path, dependency.Line) : null)).ToList();

        // Run to Cursor's hidden breakpoint, unless a breakpoint without a condition is already on that line.
        var runTo = _runTo is { } target && SolutionService.PathComparer.Equals(target.Location.Path, path)
            && !specs.Any(b => b.Line == target.Location.Line && b.Condition is null)
            ? target.Location.Line
            : (int?)null;
        if (runTo is { } line)
        {
            sent.RemoveAll(b => b.Line == line);
            specs.RemoveAll(b => b.Line == line);
            sent.Add(new SourceBreakpoint(line));
        }

        var result = await adapter.SetBreakpointsAsync(path, [.. sent], cancellationToken).ConfigureAwait(false);
        var states = new List<(int, BreakpointState)>();
        lock (_gate)
        {
            foreach (var stale in _adapterBreakpoints.Where(p => SolutionService.PathComparer.Equals(p.Value.Path, path)).Select(p => p.Key).ToList())
            {
                _adapterBreakpoints.Remove(stale);
            }

            if (runTo is not null)
            {
                _runToIds.Clear();
            }

            for (var i = 0; i < specs.Count && i < result.Length; i++)
            {
                if (result[i].Id is { } id)
                {
                    _adapterBreakpoints[id] = specs[i];
                }

                states.Add((specs[i].Line, new BreakpointState(result[i].Verified, result[i].Message)));
            }

            if (runTo is not null && result.Length == sent.Count && result[^1].Id is { } runToId)
            {
                _runToIds.Add(runToId);
            }
        }

        Breakpoints.SetStates(path, states);
    }

    private async Task SyncFunctionBreakpointsAsync()
    {
        if (_adapter is not { } adapter || State == DebugState.Starting)
        {
            return;
        }

        try
        {
            await SendFunctionBreakpointsAsync(adapter, _session.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"Function breakpoints could not be set: {ex.Message}\n"));
        }
    }

    private async Task SendFunctionBreakpointsAsync(IDebugAdapter adapter, CancellationToken cancellationToken)
    {
        var specs = Breakpoints.Functions.Where(f => f.Enabled).ToList();
        var result = await adapter.SetFunctionBreakpointsAsync([.. specs.Select(f => new FunctionBreakpoint(f.Name, f.Condition))], cancellationToken).ConfigureAwait(false);
        var states = new List<(string, BreakpointState)>();
        lock (_gate)
        {
            _adapterFunctionBreakpoints.Clear();
            for (var i = 0; i < specs.Count && i < result.Length; i++)
            {
                if (result[i].Id is { } id)
                {
                    _adapterFunctionBreakpoints[id] = specs[i];
                }

                states.Add((specs[i].Name, new BreakpointState(result[i].Verified, result[i].Message)));
            }
        }

        Breakpoints.SetFunctionStates(states);
    }

    // ------------------------------------------------------------------ events

    private async Task OnEventAsync(DapEvent e, IDebugAdapter source)
    {
        switch (e.Name)
        {
            case DapEvents.Stopped when DebugAdapter.Read(e.Body, DapJsonContext.Default.StoppedEvent) is { } stopped:
                await OnStoppedAsync(stopped).ConfigureAwait(false);
                break;
            case DapEvents.Continued:
                if (State == DebugState.Stopped)
                {
                    MarkRunning();
                }

                break;
            case DapEvents.Output when DebugAdapter.Read(e.Body, DapJsonContext.Default.OutputEvent) is { Category: not "telemetry" } output:
                // Only a session of several programs names them (CompoundDebugAdapter): a name another adapter sent isn't taken.
                Output?.Invoke(this, new DebugOutput(output.Category ?? "console", output.Output) { Program = _adapter is CompoundDebugAdapter ? output.Program : null });
                break;
            case DapEvents.Exited when DebugAdapter.Read(e.Body, DapJsonContext.Default.ExitedEvent) is { } exited:
                _exitCode = exited.ExitCode;
                _exitReported = true;
                var program = _adapter is CompoundDebugAdapter { NamesPrograms: true } programs ? programs.PartNames[0] : null;
                Output?.Invoke(this, DebugOutput.Diagnostic($"The program has exited with code {exited.ExitCode.ToString(CultureInfo.InvariantCulture)} (0x{exited.ExitCode:x}).\n") with { Program = program });
                break;
            case DapEvents.Terminated:
                _ = Task.Run(() => EndAsync(source));
                break;
            case DapEvents.Process when DebugAdapter.Read(e.Body, DapJsonContext.Default.ProcessEvent) is { SystemProcessId: { } pid }:
                OnProcess(pid);
                break;
            case DapEvents.Breakpoint when DebugAdapter.Read(e.Body, DapJsonContext.Default.BreakpointEvent) is { Breakpoint.Id: { } id } changed:
                BreakpointSpec? spec;
                FunctionBreakpointSpec? function;
                lock (_gate)
                {
                    spec = _adapterBreakpoints.GetValueOrDefault(id);
                    function = _adapterFunctionBreakpoints.GetValueOrDefault(id);
                }

                var state = new BreakpointState(changed.Breakpoint.Verified, changed.Breakpoint.Message);
                if (spec is not null)
                {
                    Breakpoints.SetStates(spec.Path, [(spec.Line, state)]);
                }
                else if (function is not null)
                {
                    Breakpoints.SetFunctionState(function.Name, state);
                }

                break;
            case DapEvents.Module when DebugAdapter.Read(e.Body, DapJsonContext.Default.ModuleEvent) is { } module:
                OnModule(module);
                break;
        }
    }

    private void OnModule(ModuleEvent e)
    {
        var id = e.Module.Id.ValueKind == System.Text.Json.JsonValueKind.String ? e.Module.Id.GetString()! : e.Module.Id.GetRawText();
        lock (_gate)
        {
            if (e.Reason == "removed")
            {
                _modules.Remove(id);
            }
            else
            {
                var order = _modules.TryGetValue(id, out var existing) ? existing.Order : _modules.Count;
                _modules[id] = new DebugModule(id, e.Module.Name, e.Module.Path, e.Module.SymbolStatus, e.Module.IsOptimized, e.Module.IsUserCode, order);
            }

            ModulesUpdated();
        }

        ModulesChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task OnStoppedAsync(StoppedEvent stopped)
    {
        if (_adapter is not { } adapter)
        {
            return;
        }

        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(_resumedAt);
        Interlocked.Increment(ref _stops);
        try
        {
            var (threadId, frames) = await StoppedThreadAsync(adapter, stopped).ConfigureAwait(false);
            if (StopExplainer is { } explainer && explainer.Claims(frames)
                && await explainer.ExplainAsync(frames, _session.Token).ConfigureAwait(false) is { } explained)
            {
                await EndRunToCursorAsync(adapter).ConfigureAwait(false);
                Threads = await adapter.ThreadsAsync(_session.Token).ConfigureAwait(false);
                SelectedThreadId = threadId;
                Frames = explained.Frames;
                SelectedFrame = explained.Selected ?? explained.Frames.FirstOrDefault(f => f.Source?.Path is not null) ?? (explained.Frames.Count > 0 ? explained.Frames[0] : null);
                var explainedInfo = new StopInfo(explained.Reason, threadId, explained.Description, explained.Exception, elapsed);
                CurrentStop = explainedInfo;
                Values.NextStop();
                SetState(DebugState.Stopped);
                Stopped?.Invoke(this, explainedInfo);
                RefreshPinnedTips();
                return;
            }

            var atRunTarget = _runTo is { } target && (IsRunToHit(stopped) || frames.Length > 0 && frames[0] is { Source.Path: { } topPath } top
                && target.Location.Matches(new BreakpointLocation(topPath, top.Line)));
            if (stopped.Reason == "breakpoint" && !atRunTarget && _runTo is { Force: true })
            {
                // Force Run to Cursor: past every other breakpoint.
                await adapter.ContinueAsync(threadId, _session.Token).ConfigureAwait(false);
                return;
            }

            var breakpoint = stopped.Reason == "breakpoint" ? FindBreakpoint(stopped, frames) : null;
            if (breakpoint is { NeedsClientHandling: true } && !atRunTarget && !adapter.AppliesBreakpointBehaviors(threadId)
                && !await ShouldBreakAsync(adapter, breakpoint, frames, threadId).ConfigureAwait(false))
            {
                await adapter.ContinueAsync(threadId, _session.Token).ConfigureAwait(false);
                return;
            }

            if (breakpoint is not null)
            {
                RecordHit(breakpoint.Location);
                if (breakpoint.Temporary)
                {
                    Breakpoints.Remove(breakpoint);
                }
            }

            ExceptionInfoResponse? exception = null;
            if (stopped.Reason == "exception" && adapter.Capabilities.SupportsExceptionInfoRequest)
            {
                try
                {
                    exception = await adapter.ExceptionInfoAsync(threadId, _session.Token).ConfigureAwait(false);
                }
                catch (DapException)
                {
                }
            }

            // Module conditions (M14b): a thrown exception breaks only in the modules its type's condition names.
            if (exception is { BreakMode: "always" } && !ExceptionSettings.ModuleAllows(ExceptionType(exception), ModuleOf(frames)))
            {
                await adapter.ContinueAsync(threadId, _session.Token).ConfigureAwait(false);
                return;
            }

            await EndRunToCursorAsync(adapter).ConfigureAwait(false);

            Threads = await adapter.ThreadsAsync(_session.Token).ConfigureAwait(false);
            if (frames.Length == 0 && stopped.Reason == "pause")
            {
                Output?.Invoke(this, DebugOutput.Diagnostic($"Paused in external code: none of the program's {Threads.Count.ToString(CultureInfo.InvariantCulture)} threads is running .NET code (it may still be starting, or be running only native code). Continue, and Break All again to see its code.\n"));
            }

            SelectedThreadId = threadId;
            Frames = frames;
            SelectedFrame = frames.FirstOrDefault(f => f.Source?.Path is not null) ?? (frames.Length > 0 ? frames[0] : null);
            var info = new StopInfo(stopped.Reason, threadId, stopped.Description ?? stopped.Text, exception, elapsed);
            CurrentStop = info;
            Values.NextStop();
            SetState(DebugState.Stopped);
            Stopped?.Invoke(this, info);
            RefreshPinnedTips();
        }
        catch (Exception ex) when (ex is DapException or DapConnectionLostException or OperationCanceledException)
        {
            Output?.Invoke(this, DebugOutput.Diagnostic($"Could not read the stopped program's state: {ex.Message}\n"));
        }
    }

    /// <summary>
    /// The thread a stop shows, and its frames: the stopped event's thread. A pause (Break All) stops every thread and
    /// names one the adapter picked: netcoredbg names the thread it was asked to pause, the first it lists, by the
    /// lowest thread id, which on Windows can be a runtime thread without managed frames, whose stack is empty (or
    /// unreadable). The stop then shows the first thread with code of the program's own (frames with source), as
    /// the classic IDE does after Break All, or else the first thread with any frames. An event that names no thread
    /// shows one the same way.
    /// </summary>
    private async Task<(int ThreadId, StackFrame[] Frames)> StoppedThreadAsync(IDebugAdapter adapter, StoppedEvent stopped)
    {
        var pause = stopped.Reason == "pause";
        StackFrame[] frames = [];
        if (stopped.ThreadId is { } reported)
        {
            try
            {
                frames = (await adapter.StackTraceAsync(reported, 200, _session.Token).ConfigureAwait(false)).StackFrames;
            }
            catch (DapException) when (pause)
            {
            }

            // A stop the IDE's code in the program made (a XAML breakpoint's break) is on the thread it names.
            if (!pause || frames.Any(HasSource) || StopExplainer?.Claims(frames) == true)
            {
                return (reported, frames);
            }
        }

        (int ThreadId, StackFrame[] Frames)? withFrames = frames.Length > 0 ? (stopped.ThreadId!.Value, frames) : null;
        DapThread[] threads = [];
        try
        {
            threads = await adapter.ThreadsAsync(_session.Token).ConfigureAwait(false);
        }
        catch (DapException) when (withFrames is not null)
        {
            threads = [];
        }

        foreach (var thread in threads)
        {
            if (thread.Id == stopped.ThreadId)
            {
                continue;
            }

            StackFrame[] stack;
            try
            {
                stack = (await adapter.StackTraceAsync(thread.Id, 200, _session.Token).ConfigureAwait(false)).StackFrames;
            }
            catch (DapException)
            {
                continue;
            }

            if (stack.Any(HasSource))
            {
                return (thread.Id, stack);
            }

            if (withFrames is null && stack.Length > 0)
            {
                withFrames = (thread.Id, stack);
            }
        }

        // No thread has frames: a program paused before its Main runs (just started, or attached to at its start), or
        // one running only native code. The stop shows the thread the event named (or else the first), with no frames:
        // the Call Stack shows [External Code], and Continue then Break All again shows the program's code.
        return withFrames ?? (stopped.ThreadId ?? (threads.Length > 0 ? threads[0].Id : 0), frames);

        static bool HasSource(StackFrame frame) => frame.Source?.Path is not null;
    }

    private static string ExceptionType(ExceptionInfoResponse exception) =>
        exception.Details?.FullTypeName ?? exception.Details?.TypeName ?? exception.ExceptionId.Replace("CLR/", string.Empty, StringComparison.Ordinal);

    /// <summary>The module (file name) of the top frame, where an exception was thrown.</summary>
    private string? ModuleOf(StackFrame[] frames)
    {
        if (frames.Length == 0 || frames[0].ModuleId is not { } id)
        {
            return null;
        }

        var key = id.ValueKind == System.Text.Json.JsonValueKind.String ? id.GetString()! : id.GetRawText();
        lock (_gate)
        {
            return _modules.TryGetValue(key, out var module) ? module.Name : null;
        }
    }

    private BreakpointSpec? FindBreakpoint(StoppedEvent stopped, StackFrame[] frames)
    {
        lock (_gate)
        {
            foreach (var id in stopped.HitBreakpointIds ?? [])
            {
                if (_adapterBreakpoints.TryGetValue(id, out var spec))
                {
                    return spec;
                }
            }
        }

        return frames.Length > 0 && frames[0] is { Source.Path: { } path } top ? Breakpoints.At(path, top.Line) : null;
    }

    private bool IsRunToHit(StoppedEvent stopped)
    {
        lock (_gate)
        {
            return stopped.HitBreakpointIds?.Any(_runToIds.Contains) == true;
        }
    }

    /// <summary>Remembers that the breakpoint at <paramref name="location"/> was hit (for dependent breakpoints).</summary>
    private void RecordHit(BreakpointLocation location)
    {
        lock (_gate)
        {
            if (!_hitLocations.Any(l => l.Matches(location)))
            {
                _hitLocations.Add(location);
            }
        }
    }

    /// <summary>Client-side dependencies, hit counts and logpoints: whether this hit shows as a stop.</summary>
    /// <summary>The stopped thread and the process, for breakpoint filters.</summary>
    private async Task<BreakpointFilterContext> FilterContextAsync(IDebugAdapter adapter, int threadId)
    {
        string? threadName = null;
        try
        {
            threadName = (await adapter.ThreadsAsync(_session.Token).ConfigureAwait(false)).FirstOrDefault(t => t.Id == threadId)?.Name;
        }
        catch (DapException)
        {
        }

        string? processName = null;
        if (ProcessId is { } pid)
        {
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById(pid);
                processName = process.ProcessName;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
            }
        }

        // The program's own thread id, which the Threads window shows and a filter names (#547: a session of programs
        // encodes its ids with the program's place).
        return new BreakpointFilterContext(adapter.DisplayThreadId(threadId), threadName, ProcessId, processName);
    }

    private async Task<bool> ShouldBreakAsync(IDebugAdapter adapter, BreakpointSpec breakpoint, StackFrame[] frames, int threadId)
    {
        if (breakpoint.Filter is { } filterText && BreakpointFilter.TryParse(filterText, out var filter, out _)
            && !filter.Matches(await FilterContextAsync(adapter, threadId).ConfigureAwait(false)))
        {
            return false;
        }

        int hits;
        lock (_gate)
        {
            if (breakpoint.DependsOn is { } dependency && !_hitLocations.Any(l => l.Matches(dependency)))
            {
                return false;
            }

            hits = _hits[breakpoint] = _hits.GetValueOrDefault(breakpoint) + 1;
        }

        if (breakpoint.HitCondition is { } condition && !BreakpointStore.HitConditionMet(condition, hits))
        {
            return false;
        }

        if (breakpoint.LogMessage is { } message)
        {
            RecordHit(breakpoint.Location);
            var text = await FormatLogMessageAsync(adapter, message, frames.Length > 0 ? frames[0] : null, threadId).ConfigureAwait(false);
            Output?.Invoke(this, new DebugOutput("console", text + "\n"));
            return false;
        }

        return true;
    }

    /// <summary>Replaces <c>{expression}</c> with its value, <c>$FUNCTION</c> and <c>$TID</c> with the frame and thread.</summary>
    internal async Task<string> FormatLogMessageAsync(IDebugAdapter adapter, string message, StackFrame? frame, int threadId)
    {
        var result = new StringBuilder();
        for (var i = 0; i < message.Length; i++)
        {
            if (message[i] == '{' && i + 1 < message.Length && message[i + 1] == '{')
            {
                result.Append('{');
                i++;
            }
            else if (message[i] == '}' && i + 1 < message.Length && message[i + 1] == '}')
            {
                result.Append('}');
                i++;
            }
            else if (message[i] == '{' && message.IndexOf('}', i) is var end and > 0)
            {
                var expression = message[(i + 1)..end];
                try
                {
                    result.Append((await adapter.EvaluateAsync(expression, frame?.Id, "watch", _session.Token).ConfigureAwait(false)).Result);
                }
                catch (DapException ex)
                {
                    result.Append(CultureInfo.InvariantCulture, $"<{ex.Message}>");
                }

                i = end;
            }
            else
            {
                result.Append(message[i]);
            }
        }

        return result.ToString()
            .Replace("$FUNCTION", frame?.Name ?? "?", StringComparison.Ordinal)
            .Replace("$TID", threadId.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private void SetState(DebugState state)
    {
        if (state == DebugState.Running)
        {
            Displays?.Resumed();
        }
        else if (state == DebugState.Idle)
        {
            Displays?.SessionEnded();
            Values.Clear();
        }

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _session.Dispose();
    }
}

/// <summary>Splits a command line into arguments the way the C runtime and .NET do (quotes, and backslashes before quotes).</summary>
public static class CommandLine
{
    public static IReadOnlyList<string> Split(string commandLine)
    {
        var args = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var hasArgument = false;
        for (var i = 0; i < commandLine.Length; i++)
        {
            var c = commandLine[i];
            if (c == '\\')
            {
                var backslashes = 0;
                while (i < commandLine.Length && commandLine[i] == '\\')
                {
                    backslashes++;
                    i++;
                }

                if (i < commandLine.Length && commandLine[i] == '"')
                {
                    current.Append('\\', backslashes / 2);
                    if (backslashes % 2 == 1)
                    {
                        current.Append('"');
                    }
                    else
                    {
                        inQuotes = !inQuotes;
                    }
                }
                else
                {
                    current.Append('\\', backslashes);
                    i--;
                }

                hasArgument = true;
            }
            else if (c == '"')
            {
                inQuotes = !inQuotes;
                hasArgument = true;
            }
            else if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (hasArgument)
                {
                    args.Add(current.ToString());
                    current.Clear();
                    hasArgument = false;
                }
            }
            else
            {
                current.Append(c);
                hasArgument = true;
            }
        }

        if (hasArgument)
        {
            args.Add(current.ToString());
        }

        return args;
    }
}
