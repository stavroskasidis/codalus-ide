using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Channels;
using System.Xml.Linq;
using ClrDebug;

namespace Codalus.Debugging.Host.NetFx;

/// <summary>
/// Starts and attaches to .NET Framework processes through the installed desktop CLR's own debugging API (M43b,
/// ADR 0076): <c>mscoree</c>'s <c>CLRCreateInstance</c> gives <c>ICLRMetaHost</c>, the runtime's
/// <c>ICLRRuntimeInfo</c> gives <c>ICorDebug</c> from its <c>mscordbi</c> (the "legacy" CLSID, which is how a
/// debugger asks a .NET Framework runtime for it), and ClrDebug (MIT) wraps the COM interfaces. Nothing is shipped
/// for it: mscoree and mscordbi come with Windows' .NET Framework.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class CorDebugger : IClrDebugger
{
    public const string V4 = "v4.0.30319";
    public const string V2 = "v2.0.50727";

    public IClrProcess Launch(NetFxDebugArguments arguments, Action<string, string> output)
    {
        var program = Path.GetFullPath(arguments.Program!);
        if (!File.Exists(program))
        {
            throw new ClrException($"{program} doesn't exist: build the project first.");
        }

        if (DesktopClr.BitnessProblem(program, Environment.Is64BitProcess) is { } problem)
        {
            throw new ClrException(problem);
        }

        var metaHost = new CLRMetaHost();
        var version = RuntimeVersion(metaHost, program);
        var target = new CorDebugTarget(CreateCorDebug(metaHost, version), version, arguments.JustMyCode);
        try
        {
            target.Launch(program, arguments, output);
            return target;
        }
        catch
        {
            target.Dispose();
            throw;
        }
    }

    public IClrProcess Attach(int processId)
    {
        System.Diagnostics.Process process;
        try
        {
            process = System.Diagnostics.Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            throw new ClrException($"There's no process {processId.ToString(CultureInfo.InvariantCulture)}.");
        }

        var runtime = DesktopClr.LoadedRuntime(process) ?? throw new ClrException($"Process {processId.ToString(CultureInfo.InvariantCulture)} ({process.ProcessName}) isn't running the desktop CLR (.NET Framework).");
        if (IsWow64(process) && Environment.Is64BitProcess)
        {
            throw new ClrException($"{process.ProcessName} is a 32-bit process, and the .NET Framework debugger here debugs 64-bit processes only. Build it for AnyCPU without Prefer32Bit, or for x64.");
        }

        var version = runtime == DesktopClr.Clr2 ? V2 : V4;
        var target = new CorDebugTarget(CreateCorDebug(new CLRMetaHost(), version), version, justMyCode: true);
        try
        {
            target.Attach(process);
            return target;
        }
        catch
        {
            target.Dispose();
            throw;
        }
    }

    private static bool IsWow64(System.Diagnostics.Process process)
    {
        try
        {
            return NativeMethods.IsWow64Process(process.Handle, out var wow64) && wow64;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The runtime a program starts on: the first installed <c>supportedRuntime</c> of its .config, else the version it was built for.</summary>
    private static string RuntimeVersion(CLRMetaHost metaHost, string program)
    {
        foreach (var supported in SupportedRuntimes(program + ".config"))
        {
            var version = supported.StartsWith("v4", StringComparison.OrdinalIgnoreCase) ? V4 : supported.StartsWith("v2", StringComparison.OrdinalIgnoreCase) ? V2 : supported;
            if (IsInstalled(metaHost, version))
            {
                return version;
            }
        }

        string built;
        try
        {
            built = metaHost.GetVersionFromFile(program);
        }
        catch (COMException ex)
        {
            throw new ClrException($"{Path.GetFileName(program)} isn't a .NET Framework program ({ex.Message}).", ex);
        }

        var wanted = built.StartsWith("v4", StringComparison.OrdinalIgnoreCase) ? V4 : built.StartsWith("v2", StringComparison.OrdinalIgnoreCase) ? V2 : built;
        if (!IsInstalled(metaHost, wanted))
        {
            throw new ClrException(wanted == V2
                ? $"{Path.GetFileName(program)} targets .NET Framework 2.0 to 3.5 (CLR 2), which isn't installed: turn on .NET Framework 3.5 in Windows Features."
                : $"The .NET Framework runtime {wanted} isn't installed.");
        }

        return wanted;
    }

    internal static IEnumerable<string> SupportedRuntimes(string configPath)
    {
        if (!File.Exists(configPath))
        {
            return [];
        }

        try
        {
            return [.. XDocument.Load(configPath).Root?.Element("startup")?.Elements("supportedRuntime").Select(e => (string?)e.Attribute("version")).OfType<string>() ?? []];
        }
        catch (Exception ex) when (ex is System.Xml.XmlException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static bool IsInstalled(CLRMetaHost metaHost, string version)
    {
        try
        {
            return metaHost.GetRuntime(version, typeof(ICLRRuntimeInfo).GUID) is not null;
        }
        catch (COMException)
        {
            return false;
        }
    }

    private static CorDebug CreateCorDebug(CLRMetaHost metaHost, string version)
    {
        try
        {
            var runtime = new CLRRuntimeInfo((ICLRRuntimeInfo)metaHost.GetRuntime(version, typeof(ICLRRuntimeInfo).GUID));
            var corDebug = new CorDebug((ICorDebug)runtime.GetInterface(ClrDebug.Extensions.CLSID_CLRDebuggingLegacy, typeof(ICorDebug).GUID));
            corDebug.Initialize();
            return corDebug;
        }
        catch (COMException ex)
        {
            throw new ClrException($"The .NET Framework {version} debugging API (mscordbi) isn't available: {ex.Message}", ex);
        }
    }
}

/// <summary>
/// One debugged process through ICorDebug: the desktop CLR's (M43b), or CoreCLR's through dbgshim (M54, ADR 0086).
/// Its callbacks become <see cref="ClrEvent"/>s.
/// </summary>
internal sealed class CorDebugTarget : IClrProcess
{
    private readonly CorDebug _corDebug;
    private readonly CorDebugManagedCallback _callback = new();
    private readonly Channel<ClrEvent> _events = Channel.CreateUnbounded<ClrEvent>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Lock _gate = new();
    private readonly Dictionary<(ulong, string), CorModule> _modules = [];
    private readonly Dictionary<int, CorThread> _threads = [];
    private readonly Dictionary<(ulong Module, int Method, int Offset, int Version), CorBreakpoint> _breakpoints = [];
    private readonly List<CorDebugHandleValue> _handles = [];
    private readonly List<Task> _pumps = [];
    private CorDebugProcess? _process;
    private System.Diagnostics.Process? _os;
    private CorDebugStepper? _stepper;
    private TaskCompletionSource<bool>? _eval;
    private readonly List<string> _evalCallbacks = [];
    private long _evalStarted;
    private volatile bool _exited;
    private int _exiting;
    private CoreClr.LaunchedProgram? _launched;

    /// <summary>
    /// How long the session waits for the runtime's <c>ExitProcess</c> once the launcher has said the program ended,
    /// before it ends without it (<see cref="FollowLauncherAsync"/>).
    /// </summary>
    internal static readonly TimeSpan ExitProcessGrace = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long a callback waits for the session to handle a module, thread or log event before it continues anyway
    /// (<see cref="QueueThenContinue"/>): the session doesn't stop on those, so going on is what it would say.
    /// </summary>
    internal static readonly TimeSpan HandledWait = TimeSpan.FromSeconds(30);

    /// <summary>
    /// <c>CODALUS_CLR_DEBUGGER_DROP_EXIT_PROCESS=1</c> (tests only): the runtime's <c>ExitProcess</c> is logged and
    /// dropped, as on Linux CI (run 44879237998), so a test can see the session end without it.
    /// </summary>
    private static readonly bool s_dropExitProcess = Environment.GetEnvironmentVariable("CODALUS_CLR_DEBUGGER_DROP_EXIT_PROCESS") == "1";

    public CorDebugTarget(CorDebug corDebug, string version, bool justMyCode)
    {
        _corDebug = corDebug;
        RuntimeVersion = version;
        JustMyCode = justMyCode;
        _callback.OnAnyEvent += OnEvent;
        _corDebug.SetManagedHandler(_callback);
    }

    public int Id { get; private set; }

    public string RuntimeVersion { get; }

    public bool JustMyCode { get; }

    /// <summary>Counts the times the process ran: frames are re-read after it has (ICorDebug neuters them).</summary>
    public int Generation { get; private set; }

    /// <summary>
    /// Told what each continue continues, just before it (the adapter's log, which flushes every line). macOS CI once
    /// lost the debugger to a segmentation fault in mscordbi's transport thread (<c>DbgTransportSession::TransportWorker</c>)
    /// while a thread-pool thread was in <c>CordbProcess::ContinueInternal</c>, as the program ended (run 43344309044,
    /// <c>ClrDebuggerTests</c>): the log's last line says which event that continue was for, next time.
    /// </summary>
    public Action<string>? Continuing { get; set; }

    public ChannelReader<ClrEvent> Events => _events.Reader;

    /// <summary>
    /// A CoreCLR program the launcher started (ADR 0086): its exit code comes from the launcher, which is its parent, and
    /// a detach tells the launcher to leave it running.
    /// </summary>
    public CoreClr.LaunchedProgram? Launched
    {
        get => _launched;
        set
        {
            _launched = value;
            if (value is not null)
            {
                _ = FollowLauncherAsync(value);
            }
        }
    }

    /// <summary>
    /// The session ends when the program does, even when the runtime's <c>ExitProcess</c> never comes. On Linux CI (the
    /// nightly, run 44879237998, <c>RuntimeAsyncDebuggingTests</c>) a program wrote its last line and returned from
    /// <c>Main</c>, and no <c>ExitProcess</c> reached the adapter (its log ends with the output): the session never
    /// said <c>exited</c>, and the IDE would have shown a program running that wasn't. The launcher, the program's
    /// parent, knows when it ended; <see cref="ExitProcessGrace"/> after that, the session ends without the runtime.
    /// </summary>
    private async Task FollowLauncherAsync(CoreClr.LaunchedProgram launched)
    {
        var code = await launched.Exited.ConfigureAwait(false);
        if (_exited)
        {
            return;
        }

        Continuing?.Invoke($"[clr] the launcher says the program ended{(code is { } c ? " with exit code " + c.ToString(CultureInfo.InvariantCulture) : string.Empty)}");
        await Task.Delay(ExitProcessGrace).ConfigureAwait(false);
        if (_exited)
        {
            return;
        }

        Continuing?.Invoke($"[clr] no ExitProcess from the runtime {ExitProcessGrace.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s after the program ended: the session ends without it");
        Exit();
    }

    private CorDebugProcess Process => !_exited && _process is { } process ? process : throw new ClrException("The process isn't running.");

    // ------------------------------------------------------------------ starting

    [SupportedOSPlatform("windows")]
    public void Launch(string program, NetFxDebugArguments arguments, Action<string, string> output)
    {
        var commandLine = DesktopClr.CommandLine(program, arguments.Args ?? []);
        var environment = EnvironmentBlock(arguments.Env);
        var cwd = string.IsNullOrEmpty(arguments.Cwd) ? Path.GetDirectoryName(program) : arguments.Cwd;
        AnonymousPipeServerStream? stdout = null, stderr = null, stdin = null;
        try
        {
            STARTUPINFOW? startup = null;
            var flags = CreateProcessFlags.CREATE_UNICODE_ENVIRONMENT;
            if (arguments.NewConsole)
            {
                flags |= CreateProcessFlags.CREATE_NEW_CONSOLE;
            }
            else
            {
                // The Debug Console: the program's output through pipes, and no input (its stdin is at its end).
                stdout = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                stderr = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                stdin = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
                flags |= CreateProcessFlags.CREATE_NO_WINDOW;
                startup = new STARTUPINFOW
                {
                    cb = Marshal.SizeOf<STARTUPINFOW>(),
                    dwFlags = STARTF.STARTF_USESTDHANDLES,
                    hStdInput = stdin.ClientSafePipeHandle.DangerousGetHandle(),
                    hStdOutput = stdout.ClientSafePipeHandle.DangerousGetHandle(),
                    hStdError = stderr.ClientSafePipeHandle.DangerousGetHandle(),
                };
            }

            try
            {
                _process = _corDebug.CreateProcess(commandLine, bInheritHandles: !arguments.NewConsole, dwCreationFlags: flags, lpEnvironment: environment, lpCurrentDirectory: cwd, lpStartupInfo: startup);
            }
            catch (COMException ex)
            {
                throw new ClrException($"{Path.GetFileName(program)} couldn't be started under the debugger: {ex.Message}", ex);
            }

            Id = _process.Id;
            _os = TryGetProcess(Id);
            if (stdout is not null)
            {
                stdout.DisposeLocalCopyOfClientHandle();
                stderr!.DisposeLocalCopyOfClientHandle();
                stdin!.DisposeLocalCopyOfClientHandle();
                stdin.Dispose();
                stdin = null;
                _pumps.Add(Pump(stdout, "stdout", output));
                _pumps.Add(Pump(stderr, "stderr", output));
                stdout = stderr = null;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(environment);
            stdout?.Dispose();
            stderr?.Dispose();
            stdin?.Dispose();
        }
    }

    public void Attach(System.Diagnostics.Process process)
    {
        Attach(process.Id, process.ProcessName);
        _os = process;
        try
        {
            _ = process.Handle;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    /// <summary>Attaches by the process's id alone: where the OS's process isn't there to hold (on Android, ADR 0116), its exit code isn't read.</summary>
    public void Attach(int processId, string name)
    {
        try
        {
            _process = _corDebug.DebugActiveProcess(processId, win32Attach: false);
        }
        catch (COMException ex)
        {
            throw new ClrException($"The debugger couldn't attach to {name} ({processId.ToString(CultureInfo.InvariantCulture)}): {ex.Message}", ex);
        }

        Id = processId;
    }

    /// <summary>The process, with its handle open now (its exit code is read after it ends).</summary>
    private static System.Diagnostics.Process? TryGetProcess(int id)
    {
        try
        {
            var process = System.Diagnostics.Process.GetProcessById(id);
            _ = process.Handle;
            return process;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>A Unicode environment block: this process's environment with the launch's on top.</summary>
    private static IntPtr EnvironmentBlock(Dictionary<string, string>? overrides)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            variables[(string)entry.Key] = (string?)entry.Value ?? string.Empty;
        }

        foreach (var (name, value) in overrides ?? [])
        {
            variables[name] = value;
        }

        var block = new StringBuilder();
        foreach (var (name, value) in variables)
        {
            block.Append(name).Append('=').Append(value).Append('\0');
        }

        block.Append('\0');
        return Marshal.StringToHGlobalUni(block.ToString());
    }

    private static Task Pump(AnonymousPipeServerStream pipe, string category, Action<string, string> output) =>
        Task.Run(async () =>
        {
            using (pipe)
            using (var reader = new StreamReader(pipe, Encoding.Default))
            {
                var buffer = new char[4096];
                int read;
                while ((read = await reader.ReadAsync(buffer).ConfigureAwait(false)) > 0)
                {
                    output(category, new string(buffer, 0, read));
                }
            }
        });

    // ------------------------------------------------------------------ callbacks

    /// <summary>
    /// ICorDebug's callbacks (on its own thread, the process stopped): those the session needs are queued without
    /// continuing (the session continues); the others continue here. During a func-eval everything continues, except
    /// the eval's completion, and modules and threads are still reported.
    /// </summary>
    private void OnEvent(object? sender, CorDebugManagedCallbackEventArgs e)
    {
        e.Continue = false;
        try
        {
            Dispatch(e);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or InvalidCastException or ArgumentException or NullReferenceException)
        {
            // Never leave the process stopped in a callback nobody will continue.
            _events.Writer.TryWrite(new ClrNotice($"[debugger] {e.Kind}: {ex.Message}") { Continued = true });
            ContinueFromCallback(e);
        }
    }

    private void Dispatch(CorDebugManagedCallbackEventArgs e)
    {
        var evaluating = _eval is not null;
        if (evaluating)
        {
            RecordEvalCallback(e);
        }

        switch (e)
        {
            case CreateProcessCorDebugManagedCallbackEventArgs created:
                _process ??= created.Process;
                try
                {
                    // Debugger.Log (and Debug.WriteLine's default listener) reports to the debugger only when asked.
                    created.Process.EnableLogMessages(true);
                }
                catch (COMException)
                {
                }

                ContinueFromCallback(e);
                return;
            case CreateAppDomainCorDebugManagedCallbackEventArgs domain:
                domain.AppDomain.Attach();
                ContinueFromCallback(e);
                return;
            case LoadModuleCorDebugManagedCallbackEventArgs load:
                QueueThenContinue(new ClrModuleLoaded(Module(load.Module)), e, evaluating);
                return;
            case UnloadModuleCorDebugManagedCallbackEventArgs unload:
                QueueThenContinue(new ClrModuleUnloaded(Module(unload.Module)), e, evaluating);
                lock (_gate)
                {
                    _modules.Remove(Key(unload.Module));
                }

                return;
            case CreateThreadCorDebugManagedCallbackEventArgs thread:
                QueueThenContinue(new ClrThreadStarted(Thread(thread.Thread)), e, evaluating);
                return;
            case ExitThreadCorDebugManagedCallbackEventArgs exit:
                var exited = Thread(exit.Thread);
                lock (_gate)
                {
                    _threads.Remove(exited.Id);
                }

                QueueThenContinue(new ClrThreadExited(exited), e, evaluating);
                return;
            case LogMessageCorDebugManagedCallbackEventArgs message:
                QueueThenContinue(new ClrLogMessage(message.Message), e, evaluating);
                return;
            case EvalCompleteCorDebugManagedCallbackEventArgs:
                _eval?.TrySetResult(true);
                return;
            case EvalExceptionCorDebugManagedCallbackEventArgs:
                _eval?.TrySetResult(false);
                return;
            case ExitProcessCorDebugManagedCallbackEventArgs:
                // Said in the log: whether it came, and when, next to the launcher's word (FollowLauncherAsync).
                Continuing?.Invoke(s_dropExitProcess ? "[clr] ExitProcess (dropped: CODALUS_CLR_DEBUGGER_DROP_EXIT_PROCESS)" : "[clr] ExitProcess");
                if (!s_dropExitProcess)
                {
                    Exit();
                }

                return;
        }

        if (evaluating)
        {
            ContinueFromCallback(e); // a breakpoint, a step or an exception while evaluating: not the user's stop
            return;
        }

        switch (e)
        {
            case BreakpointCorDebugManagedCallbackEventArgs hit when Breakpoint(hit.Breakpoint) is { } breakpoint:
                Queue(new ClrBreakpointHit(Thread(hit.Thread), breakpoint), e, false);
                return;
            case StepCompleteCorDebugManagedCallbackEventArgs step when Cancelled(step.Stepper) is { } cancelled:
                // A stepper cancelled while its completion was already on its way (M61: a step over an await ends where
                // the call resumes, on another thread, while the step's own stepper ran on): not the current step's end.
                // Which stepper it was, and which one runs now, by their numbers in "continue (step N)" (Linux CI, run
                // 43828283396: after a Step Out, a cancelled stepper's completion and no stop, the log naming neither).
                Continuing?.Invoke($"[clr] a cancelled step's completion (step {cancelled.ToString(CultureInfo.InvariantCulture)} on thread {Thread(step.Thread).Id.ToString(CultureInfo.InvariantCulture)}; "
                    + (_stepper is null ? "no step runs)" : $"step {_stepperNumber.ToString(CultureInfo.InvariantCulture)} runs)"));
                ContinueFromCallback(e);
                return;
            case StepCompleteCorDebugManagedCallbackEventArgs step:
                _stepper = null;
                Continuing?.Invoke($"[clr] step {_stepperNumber.ToString(CultureInfo.InvariantCulture)} completed on thread {Thread(step.Thread).Id.ToString(CultureInfo.InvariantCulture)}");
                Queue(new ClrStepCompleted(Thread(step.Thread)), e, false);
                return;
            case FunctionRemapOpportunityCorDebugManagedCallbackEventArgs remap:
                Queue(new ClrRemapOpportunity(Thread(remap.Thread), Module(remap.OldFunction.Module), (int)remap.OldFunction.Token.Value, remap.OldILOffset), e, false);
                return;
            case FunctionRemapCompleteCorDebugManagedCallbackEventArgs remapped:
                Queue(new ClrRemapCompleted(Thread(remapped.Thread)), e, false);
                return;
            case BreakCorDebugManagedCallbackEventArgs userBreak:
                Queue(new ClrUserBreak(Thread(userBreak.Thread)), e, false);
                return;
            case Exception2CorDebugManagedCallbackEventArgs exception when exception.EventType != CorDebugExceptionCallbackType.DEBUG_EXCEPTION_CATCH_HANDLER_FOUND:
                var stage = exception.EventType switch
                {
                    CorDebugExceptionCallbackType.DEBUG_EXCEPTION_USER_FIRST_CHANCE => ClrExceptionStage.UserFirstChance,
                    CorDebugExceptionCallbackType.DEBUG_EXCEPTION_UNHANDLED => ClrExceptionStage.Unhandled,
                    _ => ClrExceptionStage.FirstChance,
                };
                Queue(new ClrExceptionThrown(Thread(exception.Thread), stage), e, false);
                return;
            default:
                ContinueFromCallback(e);
                return;
        }
    }

    private void Queue(ClrEvent clrEvent, CorDebugManagedCallbackEventArgs e, bool continueNow)
    {
        if (continueNow)
        {
            _events.Writer.TryWrite(clrEvent with { Continued = true });
            ContinueFromCallback(e);
        }
        else
        {
            // Said before the session can continue it: the program is stopped until then, so the session's continue
            // follows this line (Linux CI, run 46055339275: a thread's exit between an exception's two stages came
            // between the first stage's line and the second's continue, which the log didn't name).
            Continuing?.Invoke("[clr] to the session: " + EventName(e));
            _events.Writer.TryWrite(clrEvent);
        }
    }

    /// <summary>
    /// An event the session handles without stopping (a module, a thread, a log message): it's queued, this callback
    /// waits until the session has handled it (a module's breakpoints bound), and the continue goes from here, the
    /// runtime's callback thread. The session continued them from its own thread, and on macOS a continue from there
    /// as the program ended crashed mscordbi: its transport thread faulted (<c>DbgTransportSession::TransportWorker</c>,
    /// a null access) while a thread-pool thread was sending the continue (<c>CordbRCEventThread::SendIPCEvent</c>) and
    /// the callback thread handled the exit (<c>ExitProcessWorkItem::Do</c>); the adapter's log ended with
    /// "continue (the session's)" after a module that loaded during the exit (CI runs 43344309044 and 45578318597). On
    /// the callback thread the continue and the exit's handling are one after the other. Breakpoints, steps and
    /// exceptions aren't held here: the session may evaluate on those (a condition), which needs this thread.
    /// </summary>
    private void QueueThenContinue(ClrEvent clrEvent, CorDebugManagedCallbackEventArgs e, bool evaluating)
    {
        if (evaluating)
        {
            Queue(clrEvent, e, true);
            return;
        }

        var handled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_events.Writer.TryWrite(clrEvent with { Resume = go => handled.TrySetResult(go) }))
        {
            ContinueFromCallback(e); // the session has ended
            return;
        }

        bool resume;
        if (handled.Task.Wait(HandledWait))
        {
            resume = handled.Task.Result;
        }
        else
        {
            Continuing?.Invoke($"[clr] the session didn't handle {clrEvent.GetType().Name} in {HandledWait.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s: it continues");
            resume = true;
        }

        if (resume)
        {
            ContinueFromCallback(e);
        }
    }

    /// <summary>A callback's name in the adapter's log: <c>LoadModule</c>, <c>Exception2</c>.</summary>
    private static string EventName(CorDebugManagedCallbackEventArgs e) =>
        e.GetType().Name.Replace("CorDebugManagedCallbackEventArgs", string.Empty, StringComparison.Ordinal);

    private void ContinueFromCallback(CorDebugManagedCallbackEventArgs e)
    {
        try
        {
            Generation++;
            Continuing?.Invoke("[clr] continue after " + EventName(e));
            (e.Controller ?? (CorDebugController?)_process)?.Continue(false);
        }
        catch (COMException)
        {
            // The process is ending.
        }
    }

    private void Exit()
    {
        // Once: from the runtime's ExitProcess or from the launcher's word, whichever is first.
        if (_exited || Interlocked.Exchange(ref _exiting, 1) == 1)
        {
            return;
        }

        _exited = true;

        // Each step said in the log, with its time: on Linux arm64 CI (run 46956989021, ClrDebuggerFeatureTests'
        // frozen thread) the log ended with "ExitProcess" and the session never sent exited, though every wait here
        // is bounded; next time the log says which step was the last.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int? code = null;
        try
        {
            if (Launched is { } launched)
            {
                code = launched.WaitForExit(TimeSpan.FromSeconds(5));
            }
            else if (_os is { } os && os.WaitForExit(5000))
            {
                code = os.ExitCode;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }

        Continuing?.Invoke($"[clr] exit: exit code {(code is { } c ? c.ToString(CultureInfo.InvariantCulture) : "unknown")} after {clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} ms");
        var read = false;
        try
        {
            // The program's last output before its end: the pipes are at their end once it has exited.
            read = Task.WaitAll([.. _pumps], TimeSpan.FromSeconds(3));
        }
        catch (AggregateException)
        {
        }

        _eval?.TrySetCanceled();
        var queued = _events.Writer.TryWrite(new ClrExited(code));
        _events.Writer.TryComplete();
        Continuing?.Invoke($"[clr] exit: output {(read ? "read to its end" : "not at its end after 3 s")}, the end {(queued ? "queued for the session" : "not queued (the session has ended)")} after {clock.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture)} ms");
    }

    // ------------------------------------------------------------------ control

    public void Continue()
    {
        ReleaseHandles();
        Generation++;
        Continuing?.Invoke("[clr] continue (the session's)");
        Translate(() => Process.Continue(false));
    }

    public void Pause() => Translate(() => Process.Stop(0));

    public void Terminate()
    {
        if (_exited || _process is null)
        {
            return;
        }

        Translate(() =>
        {
            try
            {
                _process.Stop(0);
            }
            catch (COMException)
            {
            }

            _process.Terminate(0);
        });
    }

    public void Detach()
    {
        if (_exited || _process is null)
        {
            return;
        }

        Translate(() =>
        {
            CancelStep();
            try
            {
                _process.Stop(0);
            }
            catch (COMException)
            {
            }

            ReleaseHandles();

            _process.Detach();
        });
        try
        {
            Launched?.Detach();
        }
        catch (ClrException)
        {
        }

        _exited = true;
        _events.Writer.TryWrite(new ClrExited(null));
        _events.Writer.TryComplete();
    }

    /// <summary>
    /// The process's threads; none once it has exited. The runtime's process is gone then: asking it crashed the
    /// adapter on macOS (a SIGSEGV in <c>CordbProcess::EnumerateThreads</c>, macOS CI, run 43755266667), and every
    /// call into it after the exit fails (<see cref="Process"/>).
    /// </summary>
    public IReadOnlyList<IClrThread> Threads() =>
        _exited ? [] : Translate(() => Process.Threads.Select(Thread).Cast<IClrThread>().ToList());

    public IClrBreakpoint CreateBreakpoint(IClrModule module, int methodToken, int ilOffset) =>
        Translate(() =>
        {
            var corModule = (CorModule)module;
            // The method's current version: an edit (M55) makes a new one, which later calls run.
            var function = corModule.Raw.GetFunctionFromToken(new mdMethodDef(methodToken));
            var breakpoint = new CorBreakpoint(function.ILCode.CreateBreakpoint(ilOffset));
            breakpoint.Activate(true);
            lock (_gate)
            {
                _breakpoints[(corModule.Raw.BaseAddress.Value, methodToken, ilOffset, function.VersionNumber)] = breakpoint;
            }

            return (IClrBreakpoint)breakpoint;
        });

    public bool EnableEditAndContinue(IClrModule module) =>
        ((CorModule)module).Raw.TrySetJITCompilerFlags(CorDebugJITCompilerFlags.CORDEBUG_JIT_ENABLE_ENC) == HRESULT.S_OK;

    /// <summary><c>IMetaDataImport</c>'s interface id.</summary>
    private static readonly Guid s_metadataImport = new("7DAC8207-D3AE-4C75-9B67-92801A497D44");

    public unsafe void ApplyChanges(IClrModule module, byte[] metadataDelta, byte[] ilDelta)
    {
        // mscordbi reads the module's metadata for the edit through an importer it creates when it first needs one (a
        // stop's stack walk does); applied before that (a program that hasn't stopped yet), ApplyChanges crashed the
        // adapter in mscordbi (Windows, .NET 11 RC3). Asking for the importer first creates it.
        ((CorModule)module).Raw.TryGetMetaDataInterface(s_metadataImport, out _);
        HRESULT result;
        fixed (byte* metadata = metadataDelta)
        fixed (byte* il = ilDelta)
        {
            result = ((CorModule)module).Raw.TryApplyChanges(metadataDelta.Length, (IntPtr)metadata, ilDelta.Length, (IntPtr)il);
        }

        if (result != HRESULT.S_OK)
        {
            throw new ClrException(Enum.IsDefined(result) ? result.ToString() : "0x" + ((int)result).ToString("X8", CultureInfo.InvariantCulture));
        }
    }

    public void Remap(IClrThread thread, int ilOffset) =>
        Translate(() =>
        {
            if (((CorThread)thread).Raw.ActiveFrame?.Raw is not ICorDebugILFrame frame)
            {
                throw new ClrException("The thread's innermost frame isn't managed code.");
            }

            new CorDebugILFrame(frame).RemapFunction(ilOffset);
            Generation++;
        });

    public byte[]? Il(IClrModule module, int methodToken)
    {
        try
        {
            var code = ((CorModule)module).Raw.GetFunctionFromToken(new mdMethodDef(methodToken)).ILCode;
            var size = code.Size;
            return size <= 0 ? [] : code.GetCode(0, size, size);
        }
        catch (COMException)
        {
            return null;
        }
    }

    public int CodeVersion(IClrModule module, int methodToken) =>
        Translate(() => ((CorModule)module).Raw.GetFunctionFromToken(new mdMethodDef(methodToken)).VersionNumber);

    private CorBreakpoint? Breakpoint(CorDebugBreakpoint breakpoint)
    {
        if (breakpoint.Raw is not ICorDebugFunctionBreakpoint raw)
        {
            return null;
        }

        var function = new CorDebugFunctionBreakpoint(raw);
        var key = (function.Function.Module.BaseAddress.Value, (int)function.Function.Token.Value, function.Offset, function.Function.VersionNumber);
        lock (_gate)
        {
            return _breakpoints.GetValueOrDefault(key);
        }
    }

    public void Step(IClrThread thread, ClrStep step) =>
        Translate(() =>
        {
            CancelStep();
            var corThread = ((CorThread)thread).Raw;
            CorDebugFrame? frame = null;
            try
            {
                frame = corThread.ActiveFrame;
            }
            catch (COMException)
            {
            }

            var stepper = frame?.Raw is ICorDebugILFrame ? frame.CreateStepper() : corThread.CreateStepper();
            stepper.SetUnmappedStopMask(CorDebugUnmappedStop.STOP_NONE);
            stepper.SetInterceptMask(CorDebugIntercept.INTERCEPT_NONE);
            if (step.JustMyCode)
            {
                try
                {
                    stepper.SetJMC(true);
                }
                catch (COMException)
                {
                    // Not a Just My Code stepper (CLR 2's): it steps everywhere, and the session steps out of code that isn't the user's.
                }
            }

            if (step.Kind == ClrStepKind.Out)
            {
                stepper.StepOut();
            }
            else if (step.Ranges.Count > 0)
            {
                var size = step.Native ? int.MaxValue : frame?.Function.ILCode.Size ?? int.MaxValue;
                var ranges = step.Ranges.Select(r => new COR_DEBUG_STEP_RANGE { startOffset = r.Start, endOffset = Math.Min(r.End, size) }).ToArray();
                stepper.SetRangeIL(!step.Native);
                stepper.StepRange(step.Kind == ClrStepKind.Into, ranges, ranges.Length);
            }
            else
            {
                stepper.Step(step.Kind == ClrStepKind.Into);
            }

            _stepper = stepper;
            _stepperNumber = ++_steppers;
            ReleaseHandles();
            Generation++;
            Continuing?.Invoke($"[clr] continue (step {_stepperNumber.ToString(CultureInfo.InvariantCulture)}, {step.Kind.ToString().ToLowerInvariant()}{(step.JustMyCode ? ", Just My Code" : "")}, on thread {thread.Id.ToString(CultureInfo.InvariantCulture)})");
            Process.Continue(false);
        });

    /// <summary>The steppers cancelled last (M61), whose completions are dropped when they come after all, with their numbers.</summary>
    private readonly Queue<(CorDebugStepper Stepper, int Number)> _cancelled = new();

    /// <summary>How many steppers the session started, and the number of the one running (<see cref="_stepper"/>), for the log.</summary>
    private int _steppers;
    private int _stepperNumber;

    /// <summary>
    /// The number of a completed stepper that was cancelled; null for any other. By reference: ClrDebug hands out one
    /// wrapper per stepper. Were it ever another wrapper, the completion would be taken as the step's, as before.
    /// </summary>
    private int? Cancelled(CorDebugStepper? stepper)
    {
        lock (_gate)
        {
            return stepper is null ? null : _cancelled.Where(c => ReferenceEquals(c.Stepper.Raw, stepper.Raw)).Select(c => (int?)c.Number).FirstOrDefault();
        }
    }

    public void CancelStep()
    {
        if (_stepper is { } stepper)
        {
            lock (_gate)
            {
                if (_cancelled.Count >= 8)
                {
                    _cancelled.Dequeue();
                }

                _cancelled.Enqueue((stepper, _stepperNumber));
            }

            _stepper = null;
            try
            {
                stepper.Deactivate();
            }
            catch (COMException)
            {
            }
        }
    }

    public void SetUserCode(IClrModule module, bool userCode) =>
        Translate(() => ((CorModule)module).Raw.SetJMCStatus(userCode, 0, []));

    public void SetUserCode(IClrModule module, int methodToken, bool userCode) =>
        Translate(() => ((CorModule)module).Raw.GetFunctionFromToken(new mdMethodDef(methodToken)).JMCStatus = userCode);

    public IClrValue GetStaticField(IClrThread thread, ClrType type, int fieldToken) =>
        Translate(() =>
        {
            var frame = ((CorThread)thread).Raw.ActiveFrame;
            var raw = type.Native is CorDebugType native && native.TypeParameters.Length > 0
                ? native.GetStaticFieldValue(new mdFieldDef(fieldToken), frame?.Raw)
                : ((CorModule)type.Module!).Raw.GetClassFromToken(new mdTypeDef(type.Token)).GetStaticFieldValue(fieldToken, frame?.Raw);
            return CorValue.Wrap(this, raw);
        });

    // ------------------------------------------------------------------ frozen threads, return values, kept objects (M58)

    private readonly HashSet<int> _frozen = [];
    private readonly List<CorDebugHandleValue> _kept = [];

    internal bool IsFrozen(int threadId)
    {
        lock (_gate)
        {
            return _frozen.Contains(threadId);
        }
    }

    internal void Freeze(CorThread thread, bool frozen) =>
        Translate(() =>
        {
            thread.Raw.DebugState = frozen ? CorDebugThreadState.THREAD_SUSPEND : CorDebugThreadState.THREAD_RUN;
            lock (_gate)
            {
                _ = frozen ? _frozen.Add(thread.Id) : _frozen.Remove(thread.Id);
            }
        });

    /// <summary>A func-eval lets every thread run again when it's done: the frozen ones are suspended again.</summary>
    private void FreezeAgain()
    {
        List<CorThread> frozen;
        lock (_gate)
        {
            frozen = [.. _threads.Values.Where(t => _frozen.Contains(t.Id))];
        }

        foreach (var thread in frozen)
        {
            try
            {
                thread.Raw.DebugState = CorDebugThreadState.THREAD_SUSPEND;
            }
            catch (COMException)
            {
            }
        }
    }

    /// <summary>The frames ICorDebug handed out are stale (Set Next Statement): they're read again.</summary>
    internal void FramesChanged() => Generation++;

    internal static string SetIpProblem(HRESULT result) => result switch
    {
        HRESULT.CORDBG_E_CANT_SET_IP_INTO_FINALLY => "The next statement can't be set into a finally block.",
        HRESULT.CORDBG_E_CANT_SET_IP_OUT_OF_FINALLY => "The next statement can't be set out of a finally block.",
        HRESULT.CORDBG_E_CANT_SET_IP_INTO_CATCH => "The next statement can't be set into a catch block.",
        HRESULT.CORDBG_E_CANT_SET_IP_OUT_OF_FINALLY_ON_WIN64 => "The next statement can't be set out of a finally block.",
        HRESULT.CORDBG_E_CANT_SET_IP_OUT_OF_CATCH_ON_WIN64 => "The next statement can't be set out of a catch block.",
        HRESULT.CORDBG_E_SET_IP_NOT_ALLOWED_ON_NONLEAF_FRAME => "The next statement can be set only in the innermost frame.",
        HRESULT.CORDBG_E_SET_IP_IMPOSSIBLE => "The next statement can't be set there.",
        HRESULT.CORDBG_E_SET_IP_NOT_ALLOWED_ON_EXCEPTION => "The next statement can't be set while an exception is being thrown.",
        HRESULT.CORDBG_E_CANT_SETIP_INTO_OR_OUT_OF_FILTER => "The next statement can't be set into or out of an exception filter.",
        _ => "The next statement can't be set there (" + (Enum.IsDefined(result) ? result.ToString() : "0x" + ((int)result).ToString("X8", CultureInfo.InvariantCulture)) + ").",
    };

    public IClrValue? ReturnValue(IClrThread thread, int callIlOffset)
    {
        try
        {
            var corThread = ((CorThread)thread).Raw;
            if (corThread.ActiveFrame?.Raw is not ICorDebugILFrame il || new CorDebugILFrame(il).TryGetReturnValueForILOffset(callIlOffset, out var value) != HRESULT.S_OK || value is null)
            {
                return null;
            }

            if (StrongHandle(value) is { } handle)
            {
                lock (_gate)
                {
                    _kept.Add(handle);
                }

                return CorValue.OfHandle(this, handle);
            }

            return CorValue.Result(this, corThread, value);
        }
        catch (Exception ex) when (ex is COMException or ClrException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>A strong handle to the object a reference points at; null for null and for a value that isn't on the heap.</summary>
    private static CorDebugHandleValue? StrongHandle(CorDebugValue value) =>
        value.Raw is ICorDebugReferenceValue referenceRaw && new CorDebugReferenceValue(referenceRaw) is { IsNull: false } reference
            && reference.Dereference().Raw is ICorDebugHeapValue2 heap
            && heap.CreateHandle(CorDebugHandleType.HANDLE_STRONG, out var raw) == HRESULT.S_OK && raw is not null
            ? new CorDebugHandleValue(raw)
            : null;

    public IClrValue? Keep(IClrValue value, out Action release)
    {
        release = static () => { };
        if (ClrLiveValue.Unwrap(value) is not CorValue cor || Translate(() => StrongHandle(cor.Original)) is not { } handle)
        {
            return null;
        }

        release = () =>
        {
            try
            {
                handle.Dispose();
            }
            catch (COMException)
            {
            }
        };
        return CorValue.OfHandle(this, handle);
    }

    public void ReleaseKept()
    {
        List<CorDebugHandleValue> kept;
        lock (_gate)
        {
            kept = [.. _kept];
            _kept.Clear();
        }

        foreach (var handle in kept)
        {
            try
            {
                handle.Dispose();
            }
            catch (COMException)
            {
            }
        }
    }

    // ------------------------------------------------------------------ func-eval

    public IClrValue Call(IClrThread thread, IClrModule module, int methodToken, IReadOnlyList<ClrType> typeArguments, IReadOnlyList<IClrValue> arguments, TimeSpan timeout) =>
        (IClrValue?)Evaluate(thread, timeout, eval =>
        {
            var function = ((CorModule)module).Raw.GetFunctionFromToken(new mdMethodDef(methodToken));
            var types = typeArguments.Select(t => t.Native as CorDebugType).ToList();
            var values = arguments.Select(a => ((CorValue)ClrLiveValue.Unwrap(a)).Original.Raw).ToArray();
            if (types.Count > 0 && types.All(t => t is not null))
            {
                eval.CallParameterizedFunction(function.Raw, types.Count, [.. types.Select(t => t!.Raw)], values.Length, values);
            }
            else
            {
                eval.CallFunction(function.Raw, values.Length, values);
            }
        }) ?? ClrVoidValue.Instance;

    public IClrValue NewString(IClrThread thread, string text, TimeSpan timeout) =>
        Evaluate(thread, timeout, eval => eval.NewString(text)) ?? throw new ClrException("The string wasn't created.");

    public IClrValue Box(IClrThread thread, IClrModule module, int typeToken, object value, TimeSpan timeout)
    {
        // An object of the primitive's type without running a constructor (a box of zero), then the value written into it.
        var boxed = Evaluate(thread, timeout, eval => eval.NewObjectNoConstructor(((CorModule)module).Raw.GetClassFromToken(new mdTypeDef(typeToken)).Raw))
            ?? throw new ClrException("The value couldn't be boxed.");
        Translate(() =>
        {
            if (boxed.Original.Raw is not ICorDebugReferenceValue reference || new CorDebugReferenceValue(reference).Dereference().Raw is not ICorDebugBoxValue box
                || new CorDebugBoxValue(box).Object.Raw is not ICorDebugGenericValue inner)
            {
                throw new ClrException("The value couldn't be boxed.");
            }

            CorValue.Write(new CorDebugGenericValue(inner), value);
        });
        return boxed;
    }

    public IClrModule? FindModule(Guid mvid) =>
        Translate(() =>
        {
            foreach (var module in Process.AppDomains.SelectMany(d => d.Assemblies).SelectMany(a => a.Modules).Where(m => m.IsDynamic || m.IsInMemory))
            {
                try
                {
                    if (module.GetMetaDataInterface<MetaDataImport>().ScopeProps.pmvid == mvid)
                    {
                        return (IClrModule?)Module(module);
                    }
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException)
                {
                    // A module whose metadata isn't readable yet: not ours.
                }
            }

            return null;
        });

    public unsafe byte[] ReadMemory(ulong address, int count)
    {
        if (count <= 0)
        {
            return [];
        }

        var buffer = new byte[count];
        int read;
        fixed (byte* pointer = buffer)
        {
            // Less than asked at the end of a mapped region: a page at a time finds how much is there.
            if (Process.TryReadMemory(address, count, (IntPtr)pointer, out read) != HRESULT.S_OK || read <= 0)
            {
                read = 0;
                const int Page = 0x1000;
                while (read < count)
                {
                    var chunk = Math.Min(count - read, Page - (int)((address + (ulong)read) % Page));
                    if (Process.TryReadMemory(address + (ulong)read, chunk, (IntPtr)(pointer + read), out var got) != HRESULT.S_OK || got <= 0)
                    {
                        break;
                    }

                    read += got;
                }
            }
        }

        return read == count ? buffer : buffer[..read];
    }

    public unsafe int WriteMemory(ulong address, byte[] data)
    {
        if (data.Length == 0)
        {
            return 0;
        }

        fixed (byte* pointer = data)
        {
            var result = Process.TryWriteMemory(address, data.Length, (IntPtr)pointer, out var written);
            return result == HRESULT.S_OK ? written : throw new ClrException($"The memory at 0x{address:x} can't be written ({(Enum.IsDefined(result) ? result.ToString() : "0x" + ((int)result).ToString("X8", CultureInfo.InvariantCulture))}).");
        }
    }

    public IClrValue NewNull(IClrThread thread) =>
        Translate(() => (IClrValue)CorValue.Wrap(this, ((CorThread)thread).Raw.CreateEval().CreateValue(CorElementType.Class, null)));

    public IClrValue NewObject(IClrThread thread, IClrModule module, int constructorToken, IReadOnlyList<ClrType> typeArguments, IReadOnlyList<IClrValue> arguments, TimeSpan timeout) =>
        Evaluate(thread, timeout, eval =>
        {
            var constructor = ((CorModule)module).Raw.GetFunctionFromToken(new mdMethodDef(constructorToken));
            var types = typeArguments.Select(t => t.Native as CorDebugType).ToList();
            var values = arguments.Select(a => ((CorValue)ClrLiveValue.Unwrap(a)).Original.Raw).ToArray();
            if (types.Count > 0 && types.All(t => t is not null))
            {
                eval.NewParameterizedObject(constructor.Raw, types.Count, [.. types.Select(t => t!.Raw)], values.Length, values);
            }
            else
            {
                eval.NewObject(constructor.Raw, values.Length, values);
            }
        }) ?? throw new ClrException("The object wasn't created.");

    public IClrValue NewPrimitive(IClrThread thread, object value) =>
        Translate(() => (IClrValue)CorValue.Wrap(this, CreatePrimitive(((CorThread)thread).Raw, value)));

    /// <summary>A primitive value created in the debuggee (no func-eval runs).</summary>
    internal CorDebugValue CreatePrimitive(CorDebugThread thread, object value)
    {
        var created = thread.CreateEval().CreateValue(CorValue.ElementTypeOf(value), null);
        CorValue.Write(new CorDebugGenericValue((ICorDebugGenericValue)created.Raw), value);
        return created;
    }

    /// <summary>Keeps a func-eval result's handle until the process is continued (or stepped).</summary>
    internal void Hold(CorDebugHandleValue handle)
    {
        lock (_gate)
        {
            _handles.Add(handle);
        }
    }

    /// <summary>Releases the handles of func-eval results: the session drops its values when the program runs on.</summary>
    private void ReleaseHandles()
    {
        List<CorDebugHandleValue> handles;
        lock (_gate)
        {
            handles = [.. _handles];
            _handles.Clear();
        }

        foreach (var handle in handles)
        {
            try
            {
                handle.Dispose();
            }
            catch (COMException)
            {
            }
        }
    }

    /// <summary>Runs a func-eval on <paramref name="thread"/>, the other threads suspended, and waits for it (aborting it after <paramref name="timeout"/>).</summary>
    /// <summary>A func-eval's result; null when the method returns nothing.</summary>
    private CorValue? Evaluate(IClrThread thread, TimeSpan timeout, Action<CorDebugEval> start)
    {
        var corThread = ((CorThread)thread).Raw;
        CorDebugEval eval;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            eval = corThread.CreateEval();
            start(eval);
        }
        catch (COMException ex)
        {
            throw new ClrException(EvalProblem(ex), ex);
        }

        lock (_gate)
        {
            _evalCallbacks.Clear();
        }

        _evalStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        _eval = completion;
        try
        {
            Translate(() =>
            {
                Process.SetAllThreadsDebugState(CorDebugThreadState.THREAD_SUSPEND, corThread.Raw);
                Generation++;
                Continuing?.Invoke("[clr] continue (a func-eval)");
                Process.Continue(false);
            });

            bool completed;
            try
            {
                if (!WaitForEval(completion, thread, timeout))
                {
                    var threads = ThreadsOfTimedOutEval();
                    var abort = TryAbort(eval, completion);
                    var diagnostic = EvalTimeoutDiagnostic(thread, timeout, abort) + threads;
                    EvalTimedOut?.Invoke(diagnostic);
                    throw new ClrEvalTimeoutException(diagnostic);
                }

                completed = completion.Task.Result;
            }
            catch (AggregateException ex) when (ex.InnerException is TaskCanceledException)
            {
                throw new ClrException("The process ended during the evaluation.");
            }

            if (eval.TryGetResult(out var raw) == HRESULT.CORDBG_S_FUNC_EVAL_HAS_NO_RESULT && completed)
            {
                return null; // a method that returns nothing (a property's setter)
            }

            var result = Translate(() => CorValue.Result(this, corThread, raw ?? eval.Result));
            return completed ? result : throw new ClrEvalException(result, "The evaluation threw an exception.");
        }
        finally
        {
            _eval = null;
            if (!_exited)
            {
                try
                {
                    Process.SetAllThreadsDebugState(CorDebugThreadState.THREAD_RUN, null);
                }
                catch (COMException)
                {
                }

                FreezeAgain();
            }
        }
    }

    /// <summary>How long a func-eval runs before the debugger looks for a suspended thread it may be waiting on.</summary>
    internal static readonly TimeSpan ClassConstructorGrace = TimeSpan.FromMilliseconds(300);

    /// <summary>How long after <see cref="ClassConstructorGrace"/> a func-eval runs before every other thread runs too.</summary>
    internal static readonly TimeSpan OtherThreadsGrace = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Whether a thread is running a class constructor (a <c>.cctor</c> frame, or the runtime's helper that calls one):
    /// a func-eval that needs that class waits for it, which never ends while the thread is suspended.
    /// </summary>
    public Func<IClrThread, bool>? RunsClassConstructor { get; set; }

    /// <summary>
    /// Waits for a func-eval up to <paramref name="timeout"/>, letting the threads it may wait on run as the classic IDE
    /// lets threads run when an evaluation needs them. One that hasn't returned after <see cref="ClassConstructorGrace"/>
    /// may be waiting for a class constructor that a suspended thread is running (a type's initialization lock): those
    /// threads run. One that still hasn't returned <see cref="OtherThreadsGrace"/> later may be waiting on a lock that
    /// another suspended thread holds where no frame shows it: the runtime's string-literal lock, held by a thread
    /// suspended in a method's prestub (CI run 47021751613, docs/ci-flakes.md), or the program's own. Every thread but
    /// a frozen one runs then. Released threads run until the evaluation returns; a breakpoint or exception they reach
    /// meanwhile is not a stop (<see cref="Dispatch"/>).
    /// </summary>
    private bool WaitForEval(TaskCompletionSource<bool> completion, IClrThread thread, TimeSpan timeout)
    {
        var grace = timeout < ClassConstructorGrace ? timeout : ClassConstructorGrace;
        if (completion.Task.Wait(grace))
        {
            return true;
        }

        if (RunsClassConstructor is { } runs)
        {
            Release(thread, other => runs(other), released => released.Count == 0
                ? "[clr] continue (a func-eval; no suspended thread runs a class constructor)"
                : "[clr] continue (a func-eval; thread " + Ids(released) + " runs a class constructor, so it runs too)");
        }

        var others = ClassConstructorGrace + OtherThreadsGrace;
        var untilOthers = (timeout < others ? timeout : others) - System.Diagnostics.Stopwatch.GetElapsedTime(_evalStarted);
        if (untilOthers > TimeSpan.Zero && completion.Task.Wait(untilOthers))
        {
            return true;
        }

        if (System.Diagnostics.Stopwatch.GetElapsedTime(_evalStarted) < timeout)
        {
            Release(thread, _ => true, released => released.Count == 0
                ? "[clr] continue (a func-eval still running; no other thread to run)"
                : "[clr] continue (a func-eval still running after " + others.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s; thread " + Ids(released) + " runs too until it returns)");
        }

        var rest = timeout - System.Diagnostics.Stopwatch.GetElapsedTime(_evalStarted);
        return rest > TimeSpan.Zero ? completion.Task.Wait(rest) : completion.Task.IsCompleted;
    }

    private static string Ids(List<int> ids) => string.Join(", ", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Stops the program, lets the suspended threads <paramref name="release"/> picks run (never a frozen one), and continues the func-eval.</summary>
    private void Release(IClrThread evaluating, Func<CorThread, bool> release, Func<List<int>, string> describe)
    {
        List<CorThread> threads;
        lock (_gate)
        {
            threads = [.. _threads.Values.Where(t => t.Id != evaluating.Id && !_frozen.Contains(t.Id))];
        }

        try
        {
            Translate(() => Process.Stop(0));
        }
        catch (ClrException)
        {
            return;
        }

        var released = new List<int>();
        try
        {
            foreach (var other in threads)
            {
                try
                {
                    if (other.Raw.DebugState != CorDebugThreadState.THREAD_RUN && release(other))
                    {
                        other.Raw.DebugState = CorDebugThreadState.THREAD_RUN;
                        released.Add(other.Id);
                    }
                }
                catch (Exception ex) when (ex is COMException or InvalidOperationException)
                {
                }
            }
        }
        finally
        {
            Generation++;
            Continuing?.Invoke(describe(released));
            try
            {
                Translate(() => Process.Continue(false));
            }
            catch (ClrException)
            {
                // The process is ending: the wait says so.
            }
        }
    }

    /// <summary>
    /// What every thread is doing, asked on the thread that waits for a func-eval that ran past its timeout, the program
    /// stopped, before the abort (TODO(issue): DataTipDebuggerTests' throwing getter, which stalls on Windows after its
    /// catch handler is found, docs/ci-flakes.md).
    /// </summary>
    public Func<string>? DescribeThreads { get; set; }

    /// <summary>
    /// Writes a dump of the program for a func-eval that timed out, while the program is stopped to read its threads, and
    /// says where (<see cref="ProgramDump"/>); null: none (no log folder).
    /// </summary>
    public Func<string>? DumpWhileStopped { get; set; }

    /// <summary>Told every func-eval that timed out, from any request: what it saw, how the abort went, and the threads.</summary>
    public Action<string>? EvalTimedOut { get; set; }

    /// <summary>Stops the program for <see cref="DescribeThreads"/>, then lets it run on for the abort.</summary>
    private string ThreadsOfTimedOutEval()
    {
        if (DescribeThreads is not { } describe)
        {
            return string.Empty;
        }

        try
        {
            Translate(() => Process.Stop(0));
        }
        catch (ClrException ex)
        {
            return " Stopping the program to read its threads failed: " + ex.Message;
        }

        try
        {
            var threads = Environment.NewLine + "The threads before the abort, innermost frame first:" + Environment.NewLine + describe();

            // While the program is stopped, as the threads were read: its native stacks, which the list doesn't have.
            return DumpWhileStopped is { } dump ? threads + Environment.NewLine + dump().TrimStart() : threads;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or ArgumentException)
        {
            return " Reading the threads failed: " + ex.Message;
        }
        finally
        {
            try
            {
                Generation++;
                Continuing?.Invoke("[clr] continue (after reading the threads)");
                Translate(() => Process.Continue(false));
            }
            catch (ClrException)
            {
                // The process is ending: the abort says so.
            }
        }
    }

    /// <summary>Aborts a func-eval that ran too long, and says how that went (the timeout's diagnostic).</summary>
    // TODO(issue): an eval still running after the rude abort (Thread.Sleep(-1) on Linux, whose managed wait doesn't take
    // it) leaves the program running while the session thinks it's stopped: the next evaluation fails with
    // CORDBG_E_PROCESS_NOT_SYNCHRONIZED. Stop the program again, and refuse evaluations until it runs on, as the classic
    // IDE does ("a previous function evaluation timed out").
    private static string TryAbort(CorDebugEval eval, TaskCompletionSource<bool> completion)
    {
        try
        {
            eval.Abort();
            if (completion.Task.Wait(TimeSpan.FromSeconds(3)))
            {
                return "aborted";
            }

            eval.RudeAbort();
            return completion.Task.Wait(TimeSpan.FromSeconds(3)) ? "rudely aborted" : "still running after a rude abort";
        }
        catch (Exception ex) when (ex is COMException or AggregateException)
        {
            return "the abort failed: " + ex.Message;
        }
    }

    // TODO(issue): DataTipDebuggerTests' throwing getter once timed out on Windows (docs/ci-flakes.md); this says what
    // the debugger saw meanwhile, in the CLR DAP log CI keeps.
    private void RecordEvalCallback(CorDebugManagedCallbackEventArgs e)
    {
        var name = e.GetType().Name.Replace("CorDebugManagedCallbackEventArgs", "", StringComparison.Ordinal);
        if (e is Exception2CorDebugManagedCallbackEventArgs exception)
        {
            name += "(" + exception.EventType + ")";
        }

        lock (_gate)
        {
            if (_evalCallbacks.Count < 50)
            {
                _evalCallbacks.Add(name + " at " + System.Diagnostics.Stopwatch.GetElapsedTime(_evalStarted).TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms");
            }
        }
    }

    private string EvalTimeoutDiagnostic(IClrThread thread, TimeSpan timeout, string abort)
    {
        string callbacks;
        lock (_gate)
        {
            callbacks = _evalCallbacks.Count == 0 ? "none" : string.Join(", ", _evalCallbacks);
        }

        return $"A func-eval on thread {thread.Id.ToString(CultureInfo.InvariantCulture)} didn't return in {timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s ({abort}, {System.Diagnostics.Stopwatch.GetElapsedTime(_evalStarted).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s in all). Callbacks meanwhile: {callbacks}.";
    }

    private static string EvalProblem(COMException ex) => (HRESULT)ex.HResult switch
    {
        HRESULT.CORDBG_E_ILLEGAL_AT_GC_UNSAFE_POINT or HRESULT.CORDBG_E_FUNC_EVAL_BAD_START_POINT
            => "The program isn't at a point where methods can be called (step or stop at a breakpoint first).",
        _ => "The evaluation couldn't start: " + ex.Message,
    };

    // ------------------------------------------------------------------ wrappers

    internal CorModule Module(CorDebugModule module)
    {
        var key = Key(module);
        lock (_gate)
        {
            if (!_modules.TryGetValue(key, out var wrapper))
            {
                _modules[key] = wrapper = new CorModule(module);
            }

            return wrapper;
        }
    }

    private static (ulong, string) Key(CorDebugModule module) => (module.BaseAddress.Value, module.Name ?? string.Empty);

    internal CorThread Thread(CorDebugThread thread)
    {
        lock (_gate)
        {
            if (!_threads.TryGetValue(thread.Id, out var wrapper))
            {
                _threads[thread.Id] = wrapper = new CorThread(this, thread);
            }

            return wrapper;
        }
    }

    /// <summary>Runs an ICorDebug call, turning its COM errors into <see cref="ClrException"/>s with the HRESULT's name.</summary>
    internal static T Translate<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch (COMException ex)
        {
            throw new ClrException(Describe(ex), ex);
        }
    }

    internal static void Translate(Action call) => Translate(() =>
    {
        call();
        return true;
    });

    private static string Describe(COMException ex) =>
        Enum.IsDefined((HRESULT)ex.HResult) ? $"{(HRESULT)ex.HResult} ({ex.Message})" : ex.Message;

    public void Dispose()
    {
        _callback.OnAnyEvent -= OnEvent;
        try
        {
            if (!_exited && _process is not null)
            {
                Terminate();
            }

            _corDebug.Terminate();
        }
        catch (Exception ex) when (ex is COMException or ClrException)
        {
        }

        _os?.Dispose();
        Launched?.Dispose();
    }
}

internal sealed class CorModule(CorDebugModule module) : IClrModule
{
    public CorDebugModule Raw { get; } = module;

    public string Path { get; } = module.IsDynamic || module.IsInMemory ? string.Empty : module.Name ?? string.Empty;

    public bool IsDynamic { get; } = module.IsDynamic || module.IsInMemory;
}

internal sealed class CorBreakpoint(CorDebugFunctionBreakpoint breakpoint) : IClrBreakpoint
{
    public void Activate(bool active) => CorDebugTarget.Translate(() => breakpoint.Activate(active));
}

internal sealed class CorThread(CorDebugTarget target, CorDebugThread thread) : IClrThread
{
    public CorDebugThread Raw { get; } = thread;

    public int Id { get; } = thread.Id;

    public CorDebugTarget Target => target;

    public IReadOnlyList<IClrFrame> Frames() => CorDebugTarget.Translate(() =>
    {
        var result = new List<IClrFrame>();
        var index = 0;
        foreach (var chain in Raw.Chains)
        {
            if (!chain.IsManaged)
            {
                result.Add(new CorFrame(this, index++, null, "[Native Code]") { NativeIp = InstructionPointer(chain) });
                continue;
            }

            foreach (var frame in chain.Frames)
            {
                if (frame.Raw is ICorDebugILFrame il)
                {
                    result.Add(new CorFrame(this, index++, new CorDebugILFrame(il), null));
                }
                else if (frame.Raw is ICorDebugInternalFrame internalFrame)
                {
                    var type = new CorDebugInternalFrame(internalFrame).FrameType;
                    result.Add(new CorFrame(this, index++, null, type switch
                    {
                        CorDebugInternalFrameType.STUBFRAME_M2U => "[Managed to Native Transition]",
                        CorDebugInternalFrameType.STUBFRAME_U2M => "[Native to Managed Transition]",
                        CorDebugInternalFrameType.STUBFRAME_APPDOMAIN_TRANSITION => "[AppDomain Transition]",
                        CorDebugInternalFrameType.STUBFRAME_FUNC_EVAL => "[Function Evaluation]",
                        CorDebugInternalFrameType.STUBFRAME_CLASS_INIT => "[Class Initialization]",
                        CorDebugInternalFrameType.STUBFRAME_EXCEPTION => "[Exception]",
                        _ => "[External Code]",
                    }));
                }
                else
                {
                    result.Add(new CorFrame(this, index++, null, "[Native Code]"));
                }
            }
        }

        return (IReadOnlyList<IClrFrame>)result;
    });

    /// <summary>The instruction pointer of a native chain's innermost frame, or null when its registers can't be read.</summary>
    private static ulong? InstructionPointer(CorDebugChain chain)
    {
        try
        {
            var set = chain.RegisterSet;
            if (((ulong)set.RegistersAvailable & 1UL) == 0)
            {
                return null; // REGISTER_INSTRUCTION_POINTER is register 0
            }

            return set.GetRegisters((CorDebugRegister)1UL, 1) is [var ip] ? ip.Value : null;
        }
        catch (Exception ex) when (ex is COMException or ClrException or InvalidCastException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// <paramref name="frame"/>'s IL frame now (after a func-eval, frames are read again): the frame of the same method
    /// at the same place on the stack, else the same method at the same index, else the innermost of the method.
    /// </summary>
    public CorDebugILFrame? IlFrame(CorFrame frame)
    {
        var frames = Frames().OfType<CorFrame>().Where(f => f.Cached is not null && f.MethodToken == frame.MethodToken && ReferenceEquals(f.Module, frame.Module)).ToList();
        return (frames.FirstOrDefault(f => f.StackStart != 0 && f.StackStart == frame.StackStart) ?? frames.FirstOrDefault(f => f.Index == frame.Index) ?? frames.FirstOrDefault())?.Cached;
    }

    public IClrValue? CurrentException() => CorDebugTarget.Translate(() => Raw.CurrentException is { } value ? CorValue.Wrap(target, value) : null);

    public IClrValue? ThreadObject() => CorDebugTarget.Translate(() => Raw.Object is { } value ? CorValue.Wrap(target, value) : null);

    public bool Frozen => target.IsFrozen(Id);

    public void Freeze(bool frozen) => target.Freeze(this, frozen);
}

internal sealed class CorFrame : IClrFrame
{
    private readonly CorThread _thread;
    private readonly int _generation;
    private CorDebugILFrame? _reread;
    private int _rereadGeneration;

    /// <summary>A native frame's instruction pointer (<see cref="IClrFrame.NativeIp"/>).</summary>
    public ulong? NativeIp { get; init; }

    public CorFrame(CorThread thread, int index, CorDebugILFrame? frame, string? description)
    {
        _thread = thread;
        Index = index;
        Cached = frame;
        Description = description;
        _generation = thread.Target.Generation;
        if (frame is not null)
        {
            var function = frame.Function;
            Module = thread.Target.Module(function.Module);
            MethodToken = (int)function.Token.Value;
            var ip = frame.IP;
            IlOffset = ip.pnOffset;
            IsIlOffsetExact = ip.pMappingResult == CorDebugMappingResult.MAPPING_EXACT;
            try
            {
                CodeVersion = function.VersionNumber;
            }
            catch (COMException)
            {
            }
            try
            {
                StackStart = frame.StackRange.pStart.Value;
            }
            catch (COMException)
            {
            }
        }
    }

    public CorDebugILFrame? Cached { get; }

    public int Index { get; }

    /// <summary>Where the frame starts on the stack: the same frame when frames are read again.</summary>
    public ulong StackStart { get; }

    public IClrThread Thread => _thread;

    public IClrModule? Module { get; }

    public int MethodToken { get; }

    public int IlOffset { get; }

    public bool IsIlOffsetExact { get; } = true;

    public string? Description { get; }

    public int CodeVersion { get; } = 1;

    /// <summary>The frame as ICorDebug has it now: the cached one until the process ran (a func-eval), then read again.</summary>
    private CorDebugILFrame Current
    {
        get
        {
            var generation = _thread.Target.Generation;
            if (generation != _generation && (_reread is null || _rereadGeneration != generation))
            {
                _reread = _thread.IlFrame(this);
                _rereadGeneration = generation;
            }

            return (generation == _generation ? Cached : _reread) ?? throw new ClrException("The frame is no longer valid.");
        }
    }

    public IReadOnlyList<ClrType> TypeArguments
    {
        get
        {
            try
            {
                return [.. Current.TypeParameters.Select(t => CorValue.TypeOf(_thread.Target, t))];
            }
            catch (Exception ex) when (ex is COMException or InvalidCastException)
            {
                return [];
            }
        }
    }

    public IClrValue? Argument(int index) => Read(() => Current.GetArgument(index));

    public IClrValue? Local(int slot) => Read(() => Current.GetLocalVariable(slot));

    public byte[]? Il()
    {
        try
        {
            var code = Current.Function.ILCode; // the frame's own version of the method (M55)
            var size = code.Size;
            return size <= 0 ? [] : code.GetCode(0, size, size);
        }
        catch (Exception ex) when (ex is COMException or ClrException)
        {
            return null;
        }
    }

    public ClrNativeCode? NativeCode()
    {
        try
        {
            if (Current.Raw is not ICorDebugNativeFrame raw)
            {
                return null;
            }

            var native = new CorDebugNativeFrame(raw);
            var code = native.Code;
            var start = code.Address.Value;
            if (start == 0)
            {
                return null;
            }

            var map = new List<(int, int, int)>();
            try
            {
                map.AddRange(code.ILToNativeMapping.Select(m => (m.ilOffset, m.nativeStartOffset, m.nativeEndOffset)));
            }
            catch (COMException)
            {
            }

            return new ClrNativeCode(start, code.Size, start + (ulong)native.IP, map);
        }
        catch (Exception ex) when (ex is COMException or ClrException or InvalidCastException)
        {
            return null;
        }
    }

    public IReadOnlyList<(int Register, ulong Value)> Registers()
    {
        try
        {
            if (Current.Raw is not ICorDebugNativeFrame raw)
            {
                return [];
            }

            var set = new CorDebugNativeFrame(raw).RegisterSet;
            var available = (ulong)set.RegistersAvailable;
            var wanted = new List<int>();
            for (var i = 0; i < 40; i++)
            {
                if ((available & (1UL << i)) != 0)
                {
                    wanted.Add(i);
                }
            }

            ulong mask = 0;
            foreach (var i in wanted)
            {
                mask |= 1UL << i;
            }

            var values = set.GetRegisters((CorDebugRegister)mask, wanted.Count);
            return [.. wanted.Zip(values, (register, value) => (register, value.Value))];
        }
        catch (Exception ex) when (ex is COMException or ClrException or InvalidCastException)
        {
            return [];
        }
    }

    public void SetIp(int ilOffset) => CorDebugTarget.Translate(() =>
    {
        var frame = Current;
        var allowed = frame.TryCanSetIP(ilOffset);
        if ((int)allowed < 0)
        {
            throw new ClrException(CorDebugTarget.SetIpProblem(allowed));
        }

        frame.SetIP(ilOffset);
        _thread.Target.FramesChanged();
    });

    private CorValue? Read(Func<CorDebugValue> read)
    {
        try
        {
            return CorValue.Wrap(_thread.Target, read());
        }
        catch (COMException)
        {
            return null; // optimized away, or not there at this offset
        }
    }
}

/// <summary>
/// A value of the debuggee: references dereferenced and boxes opened, read lazily (M43b). ICorDebug neuters it when
/// the process runs (a func-eval included); the session reads such values again (<see cref="ClrLiveValue"/>). A
/// func-eval's result (<see cref="Result"/>) stays valid itself: an object is held by a strong handle and dereferenced
/// again, a primitive is kept and created again when it's passed to another call.
/// </summary>
internal sealed class CorValue : IClrValue
{
    private readonly CorDebugTarget _target;
    private readonly Func<CorDebugValue>? _reacquire;
    private readonly object? _snapshot;
    private CorDebugValue _original;
    private CorDebugValue _value;
    private ulong _address;
    private int _generation;
    private ClrType? _type;

    private CorValue(CorDebugTarget target, CorDebugValue original, Func<CorDebugValue>? reacquire = null, object? snapshot = null)
    {
        _target = target;
        _reacquire = reacquire;
        _snapshot = snapshot;
        (_original, _value, Kind, _address) = Open(original);
        _generation = target.Generation;
    }

    /// <summary>The value as ICorDebug has it now (a reference for objects): what a func-eval takes.</summary>
    public CorDebugValue Original
    {
        get
        {
            Refresh();
            return _original;
        }
    }

    /// <summary>The opened value now (dereferenced, unboxed).</summary>
    private CorDebugValue Value
    {
        get
        {
            Refresh();
            return _value;
        }
    }

    /// <summary>A func-eval's result after the process ran: its handle dereferenced again, or its primitive created again.</summary>
    private void Refresh()
    {
        if (_reacquire is not null && _generation != _target.Generation)
        {
            CorDebugTarget.Translate(() =>
            {
                (_original, _value, _, _address) = Open(_reacquire());
                _generation = _target.Generation;
            });
        }
    }

    public ClrValueKind Kind { get; }

    public ulong Address
    {
        get
        {
            Refresh();
            return _address;
        }
    }

    public ClrType Type => _type ??= CorDebugTarget.Translate(() => TypeOfValue(_target, Value));

    public bool IsValueType => Kind == ClrValueKind.Object && CorDebugTarget.Translate(() => Value.Raw is ICorDebugObjectValue o && new CorDebugObjectValue(o).IsValueClass);

    public object? Primitive => Kind != ClrValueKind.Primitive ? null : _snapshot ?? CorDebugTarget.Translate(() =>
    {
        var value = Value;
        return Read(new CorDebugGenericValue((ICorDebugGenericValue)value.Raw), value.Type);
    });

    public string? Text => Kind == ClrValueKind.String ? CorDebugTarget.Translate(() =>
    {
        // An empty string has nothing to read: ICorDebug answers a read of no characters with E_INVALIDARG, which showed
        // every empty string of a program as an error.
        var text = new CorDebugStringValue((ICorDebugStringValue)Value.Raw);
        var length = text.Length;
        return length == 0 ? string.Empty : text.GetString(length);
    }) : null;

    private CorDebugArrayValue Array => new((ICorDebugArrayValue)Value.Raw);

    public int Length => Kind == ClrValueKind.Array ? CorDebugTarget.Translate(() => Array.Count) : 0;

    public IReadOnlyList<int> Dimensions => Kind == ClrValueKind.Array ? CorDebugTarget.Translate(() =>
    {
        var array = Array;
        return (IReadOnlyList<int>)array.GetDimensions(array.Rank);
    }) : [];

    public IClrValue Element(int index) => CorDebugTarget.Translate(() => Wrap(_target, Array.GetElementAtPosition(index)));

    public IClrValue Field(IClrModule module, int typeToken, int fieldToken) => CorDebugTarget.Translate(() =>
    {
        var cls = ((CorModule)module).Raw.GetClassFromToken(new mdTypeDef(typeToken));
        var objectValue = new CorDebugObjectValue((ICorDebugObjectValue)Value.Raw);
        return Wrap(_target, objectValue.GetFieldValue(cls.Raw, new mdFieldDef(fieldToken)));
    });

    public void SetPrimitive(object value) => CorDebugTarget.Translate(() =>
    {
        if (Kind != ClrValueKind.Primitive || _snapshot is not null)
        {
            throw new ClrException("Only primitive values can be changed.");
        }

        Write(new CorDebugGenericValue((ICorDebugGenericValue)Value.Raw), value);
    });

    public void SetReference(IClrValue? value) => CorDebugTarget.Translate(() =>
    {
        if (_snapshot is not null || Original.Raw is not ICorDebugReferenceValue reference || Original is CorDebugHandleValue)
        {
            throw new ClrException("Only a field, an element or a variable of a class type can point elsewhere.");
        }

        if (value is not null && value.Kind != ClrValueKind.Null && value.IsValueType)
        {
            throw new ClrException("A value type's value can't be stored in a reference.");
        }

        new CorDebugReferenceValue(reference).Value = value?.Address ?? 0;
        _generation = -1; // read again
    });

    /// <summary>Wraps a value as ICorDebug gives it: null references, strings, arrays, primitives and objects (boxes opened).</summary>
    public static CorValue Wrap(CorDebugTarget target, CorDebugValue value) => new(target, value);

    /// <summary>
    /// A func-eval's result (or the exception it threw), kept valid when the process runs again, as ICorDebug's own
    /// values aren't: an object (a string, an array, a box) is held by a strong handle (released when the process is
    /// continued), a primitive is read now and created again when it's passed to another call. A value type's value
    /// can't have a handle: it's valid until the next func-eval.
    /// </summary>
    public static CorValue Result(CorDebugTarget target, CorDebugThread thread, CorDebugValue value)
    {
        if (value.Raw is ICorDebugReferenceValue referenceRaw && new CorDebugReferenceValue(referenceRaw) is { IsNull: false } reference
            && reference.Dereference().Raw is ICorDebugHeapValue2 heap
            && heap.CreateHandle(CorDebugHandleType.HANDLE_STRONG, out var raw) == HRESULT.S_OK && raw is not null)
        {
            var handle = new CorDebugHandleValue(raw);
            target.Hold(handle);
            return new CorValue(target, handle, () => handle);
        }

        var result = new CorValue(target, value);
        if (result.Kind == ClrValueKind.Primitive && result.Primitive is { } primitive && IsCreatable(primitive))
        {
            return new CorValue(target, value, () => target.CreatePrimitive(thread, primitive), primitive);
        }

        return result;
    }

    /// <summary>A value behind a strong handle the target keeps: dereferenced again after the process ran.</summary>
    public static CorValue OfHandle(CorDebugTarget target, CorDebugHandleValue handle) => new(target, handle, () => handle);

    private static bool IsCreatable(object value) => value is bool or char or sbyte or byte or short or ushort or int or uint or long or ulong or float or double;

    /// <summary>A value opened: a reference dereferenced (its address kept, for reference equality), a box opened, and its kind.</summary>
    private static (CorDebugValue Original, CorDebugValue Value, ClrValueKind Kind, ulong Address) Open(CorDebugValue value)
    {
        var original = value;
        ulong address = 0;
        if (value.Raw is ICorDebugReferenceValue referenceRaw)
        {
            var reference = new CorDebugReferenceValue(referenceRaw);
            if (reference.IsNull)
            {
                return (original, value, ClrValueKind.Null, 0);
            }

            address = reference.Value.Value;
            value = reference.Dereference();
        }

        if (value.Raw is ICorDebugBoxValue box)
        {
            value = new CorDebugBoxValue(box).Object;
        }

        var kind = value.Type switch
        {
            CorElementType.String => ClrValueKind.String,
            CorElementType.SZArray or CorElementType.Array => ClrValueKind.Array,
            CorElementType.Boolean or CorElementType.Char or CorElementType.I1 or CorElementType.U1 or CorElementType.I2 or CorElementType.U2
                or CorElementType.I4 or CorElementType.U4 or CorElementType.I8 or CorElementType.U8 or CorElementType.R4 or CorElementType.R8
                or CorElementType.I or CorElementType.U or CorElementType.Ptr or CorElementType.FnPtr => value.Raw is ICorDebugGenericValue ? ClrValueKind.Primitive : ClrValueKind.Object,
            _ => ClrValueKind.Object,
        };
        return (original, value, kind, address);
    }

    private static ClrType TypeOfValue(CorDebugTarget target, CorDebugValue value)
    {
        try
        {
            if (value.ExactType is { } exact)
            {
                return TypeOf(target, exact);
            }
        }
        catch (COMException)
        {
        }

        return Named(value.Type);
    }

    public static ClrType TypeOf(CorDebugTarget target, CorDebugType type)
    {
        switch (type.Type)
        {
            case CorElementType.Class or CorElementType.ValueType:
                var cls = type.Class;
                return new ClrType(target.Module(cls.Module), (int)cls.Token.Value, null, [.. type.TypeParameters.Select(t => TypeOf(target, t))]) { Native = type, BaseOf = () => BaseOf(target, type) };
            case CorElementType.SZArray:
                return ClrType.ArrayOf(TypeOf(target, type.FirstTypeParameter)) with { Native = type };
            case CorElementType.Array:
                return ClrType.ArrayOf(TypeOf(target, type.FirstTypeParameter), type.Rank) with { Native = type };
            default:
                return Named(type.Type) with { Native = type };
        }
    }

    private static ClrType? BaseOf(CorDebugTarget target, CorDebugType type)
    {
        try
        {
            return type.Base is { } baseType ? TypeOf(target, baseType) : null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static ClrType Named(CorElementType type) => ClrType.Named(type switch
    {
        CorElementType.Boolean => "System.Boolean",
        CorElementType.Char => "System.Char",
        CorElementType.I1 => "System.SByte",
        CorElementType.U1 => "System.Byte",
        CorElementType.I2 => "System.Int16",
        CorElementType.U2 => "System.UInt16",
        CorElementType.I4 => "System.Int32",
        CorElementType.U4 => "System.UInt32",
        CorElementType.I8 => "System.Int64",
        CorElementType.U8 => "System.UInt64",
        CorElementType.R4 => "System.Single",
        CorElementType.R8 => "System.Double",
        CorElementType.String => "System.String",
        CorElementType.I or CorElementType.Ptr or CorElementType.FnPtr => "System.IntPtr",
        CorElementType.U => "System.UIntPtr",
        _ => "System.Object",
    });

    public static CorElementType ElementTypeOf(object value) => value switch
    {
        bool => CorElementType.Boolean,
        char => CorElementType.Char,
        sbyte => CorElementType.I1,
        byte => CorElementType.U1,
        short => CorElementType.I2,
        ushort => CorElementType.U2,
        int => CorElementType.I4,
        uint => CorElementType.U4,
        long => CorElementType.I8,
        ulong => CorElementType.U8,
        float => CorElementType.R4,
        double => CorElementType.R8,
        _ => throw new ClrException($"A {value.GetType().Name} can't be created in the debuggee."),
    };

    private static unsafe object Read(CorDebugGenericValue value, CorElementType type)
    {
        var bytes = new byte[Math.Max(8, value.Size)];
        fixed (byte* pointer = bytes)
        {
            value.GetValue((IntPtr)pointer);
        }

        return type switch
        {
            CorElementType.Boolean => bytes[0] != 0,
            CorElementType.Char => BitConverter.ToChar(bytes),
            CorElementType.I1 => (sbyte)bytes[0],
            CorElementType.U1 => bytes[0],
            CorElementType.I2 => BitConverter.ToInt16(bytes),
            CorElementType.U2 => BitConverter.ToUInt16(bytes),
            CorElementType.I4 => BitConverter.ToInt32(bytes),
            CorElementType.U4 => BitConverter.ToUInt32(bytes),
            CorElementType.I8 => BitConverter.ToInt64(bytes),
            CorElementType.U8 => BitConverter.ToUInt64(bytes),
            CorElementType.R4 => BitConverter.ToSingle(bytes),
            CorElementType.R8 => BitConverter.ToDouble(bytes),
            CorElementType.U => value.Size == 8 ? new UIntPtr(BitConverter.ToUInt64(bytes)) : new UIntPtr(BitConverter.ToUInt32(bytes)),
            _ => value.Size == 8 ? new IntPtr(BitConverter.ToInt64(bytes)) : new IntPtr(BitConverter.ToInt32(bytes)),
        };
    }

    public static unsafe void Write(CorDebugGenericValue target, object value)
    {
        var bytes = value switch
        {
            bool b => [(byte)(b ? 1 : 0)],
            char c => BitConverter.GetBytes(c),
            sbyte sb => [(byte)sb],
            byte by => [by],
            short s => BitConverter.GetBytes(s),
            ushort us => BitConverter.GetBytes(us),
            int i => BitConverter.GetBytes(i),
            uint ui => BitConverter.GetBytes(ui),
            long l => BitConverter.GetBytes(l),
            ulong ul => BitConverter.GetBytes(ul),
            float f => BitConverter.GetBytes(f),
            double d => BitConverter.GetBytes(d),
            _ => throw new ClrException($"A {value.GetType().Name} can't be written to the debuggee."),
        };

        var buffer = new byte[Math.Max(bytes.Length, target.Size)];
        bytes.CopyTo(buffer, 0);
        fixed (byte* pointer = buffer)
        {
            target.SetValue((IntPtr)pointer);
        }
    }
}

[SupportedOSPlatform("windows")]
internal static partial class NativeMethods
{
    private const int StdInput = -10;
    private const int StdOutput = -11;
    private const int StdError = -12;
    private const uint HandleFlagInherit = 1;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWow64Process(IntPtr process, [MarshalAs(UnmanagedType.Bool)] out bool wow64);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial IntPtr GetStdHandle(int which);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    /// <summary>
    /// Keeps this process's standard handles (the DAP pipes to the IDE) out of the programs it starts: a debuggee
    /// started with inherited handles would otherwise hold the IDE's pipe open after the adapter exits.
    /// </summary>
    public static void DoNotInheritStandardHandles()
    {
        foreach (var which in (int[])[StdInput, StdOutput, StdError])
        {
            var handle = GetStdHandle(which);
            if (handle != IntPtr.Zero && handle != new IntPtr(-1))
            {
                SetHandleInformation(handle, HandleFlagInherit, 0);
            }
        }
    }
}
