using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Codalus.Platform;
using Codalus.Workbench.Debugging.Remote;

namespace Codalus.Workbench.Data;

/// <summary>
/// How one of the user's connections reaches a database that isn't reachable from this machine (ADR 0119): through an
/// SSH host (<see cref="Ssh"/>: the user's <c>ssh -L</c>, with <see cref="SshHost"/> as <c>user@host:port</c> or a
/// <c>~/.ssh/config</c> name; the connection string's server is the database as that host sees it) or into a Kubernetes
/// cluster (<see cref="Kubernetes"/>: the user's <c>kubectl port-forward</c> to <see cref="Resource"/>, such as
/// <c>svc/postgres</c>, in <see cref="Namespace"/> of <see cref="Context"/>, kubectl's current ones when empty; the
/// connection string's port is the resource's).
/// </summary>
public sealed record DataTunnel(string Kind, string? SshHost = null, string? Context = null, string? Namespace = null, string? Resource = null)
{
    public const string Ssh = "ssh";
    public const string Kubernetes = "kubernetes";

    /// <summary>"ssh bastion", "kubectl svc/postgres (shop, staging)".</summary>
    public string Display => Kind == Ssh
        ? "ssh " + SshHost
        : "kubectl " + Resource + (Namespace is { Length: > 0 } || Context is { Length: > 0 } ? " (" + string.Join(", ", new[] { Namespace, Context }.Where(s => s is { Length: > 0 })) + ")" : string.Empty);

    /// <summary>What is missing or wrong, in a sentence; null when it can be opened.</summary>
    public string? Validate() => Kind switch
    {
        Ssh when SshTarget.Parse(SshHost) is null => "Enter the SSH host: user@host, host:port or a name from your SSH config.",
        Kubernetes when Resource?.Trim() is not { Length: > 0 } resource || resource.Any(char.IsWhiteSpace) || resource.StartsWith('-') => "Enter the Kubernetes resource to forward to, such as svc/postgres or pod/db-0.",
        Kubernetes when Context?.Trim() is { Length: > 0 } c && (c.StartsWith('-') || c.Any(char.IsWhiteSpace)) => "The Kubernetes context isn't a valid name.",
        Kubernetes when Namespace?.Trim() is { Length: > 0 } n && (n.StartsWith('-') || n.Any(char.IsWhiteSpace)) => "The Kubernetes namespace isn't a valid name.",
        Ssh or Kubernetes => null,
        _ => $"Unknown tunnel kind '{Kind}'.",
    };
}

/// <summary>A database's TCP address as the far end of a tunnel reaches it.</summary>
public sealed record DatabaseEndpoint(string Host, int Port);

/// <summary>A tunnel couldn't be opened, or a connection string can't go through one; the message says why.</summary>
public sealed class DataTunnelException(string message) : InvalidOperationException(message);

/// <summary>
/// Reads where a connection string's database is (its server and port, the engine's default port when it has none) and
/// points it at a tunnel's end on this machine instead (ADR 0119). Only TCP addresses go through a tunnel: SQL Server's
/// named instances without a port (they need the SQL Browser's UDP), sockets and pipes, and several hosts are refused.
/// </summary>
public static class DatabaseEndpoints
{
    private static readonly string[] s_sqlServerHost = ["data source", "server", "address", "addr", "network address"];
    private static readonly string[] s_postgresHost = ["host", "server"];
    private static readonly string[] s_mySqlHost = ["server", "host", "data source", "datasource", "address", "addr", "network address"];

    public static int DefaultPort(string engine) => engine switch
    {
        DatabaseEngines.SqlServer => 1433,
        DatabaseEngines.PostgreSql => 5432,
        DatabaseEngines.MySql => 3306,
        _ => throw new DataTunnelException($"{DatabaseEngines.DisplayName(engine)} databases are files and don't go through a tunnel."),
    };

    /// <summary>The database's server and port in <paramref name="connectionString"/>.</summary>
    public static DatabaseEndpoint Read(string engine, string connectionString)
    {
        var builder = Builder(connectionString);
        switch (engine)
        {
            case DatabaseEngines.SqlServer:
            {
                var value = First(builder, s_sqlServerHost) ?? throw new DataTunnelException("The connection string has no server.");
                if (value.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase))
                {
                    value = value[4..];
                }
                else if (value.IndexOf(':', StringComparison.Ordinal) is > 0 and var colon && value[..colon].ToLowerInvariant() is "np" or "lpc" or "admin")
                {
                    throw new DataTunnelException("Only a TCP server goes through a tunnel; remove the protocol prefix (np:, lpc:, admin:).");
                }

                int? port = null;
                if (value.LastIndexOf(',') is var comma and > 0)
                {
                    port = ParsePort(value[(comma + 1)..]);
                    value = value[..comma];
                }

                if (value.IndexOf('\\', StringComparison.Ordinal) is var slash and >= 0)
                {
                    if (port is null)
                    {
                        throw new DataTunnelException(@"A named instance (server\instance) is found through the SQL Browser, which a tunnel can't reach: give the instance's port instead (server,port).");
                    }

                    value = value[..slash];
                }

                var host = value.Trim();
                if (host.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase))
                {
                    throw new DataTunnelException("LocalDB is on this machine and doesn't go through a tunnel.");
                }

                return new DatabaseEndpoint(host is "." or "(local)" ? "localhost" : NotEmpty(host), port ?? DefaultPort(engine));
            }

            case DatabaseEngines.PostgreSql:
            case DatabaseEngines.MySql:
            {
                var hostValue = First(builder, engine == DatabaseEngines.PostgreSql ? s_postgresHost : s_mySqlHost) ?? "localhost";
                if (hostValue.Contains(',', StringComparison.Ordinal))
                {
                    throw new DataTunnelException("A connection with several hosts doesn't go through a tunnel; give one.");
                }

                if (hostValue.StartsWith('/') || hostValue.StartsWith('@') || builder.TryGetValue("protocol", out var protocol) && Convert.ToString(protocol, CultureInfo.InvariantCulture)?.ToLowerInvariant() is "unix" or "unixsocket" or "pipe" or "namedpipe" or "memory" or "sharedmemory")
                {
                    throw new DataTunnelException("Only a TCP server goes through a tunnel, not a socket or a pipe.");
                }

                int? port = builder.TryGetValue("port", out var portValue) ? ParsePort(Convert.ToString(portValue, CultureInfo.InvariantCulture) ?? string.Empty) : null;
                var host = hostValue.Trim();
                // Npgsql's host:port (one host); an IPv6 address has more than one colon, or brackets.
                if (host.StartsWith('[') && host.IndexOf(']', StringComparison.Ordinal) is var close and > 0)
                {
                    if (close + 1 < host.Length && host[close + 1] == ':')
                    {
                        port = ParsePort(host[(close + 2)..]);
                    }

                    host = host[1..close];
                }
                else if (host.IndexOf(':', StringComparison.Ordinal) is var colon and > 0 && colon == host.LastIndexOf(':'))
                {
                    port = ParsePort(host[(colon + 1)..]);
                    host = host[..colon];
                }

                return new DatabaseEndpoint(NotEmpty(host), port ?? DefaultPort(engine));
            }

            default:
                throw new DataTunnelException($"{DatabaseEngines.DisplayName(engine)} databases are files and don't go through a tunnel.");
        }
    }

    /// <summary>
    /// <paramref name="connectionString"/> pointed at <c>127.0.0.1:<paramref name="localPort"/></c>. For SQL Server the
    /// server's certificate is still checked against its own name (<c>HostNameInCertificate</c>), unless the string
    /// names one or trusts any.
    /// </summary>
    public static string Through(string engine, string connectionString, int localPort, DatabaseEndpoint target)
    {
        var builder = Builder(connectionString);
        var port = localPort.ToString(CultureInfo.InvariantCulture);
        switch (engine)
        {
            case DatabaseEngines.SqlServer:
                Remove(builder, s_sqlServerHost);
                builder["Data Source"] = "tcp:127.0.0.1," + port;
                var trusts = builder.TryGetValue("trustservercertificate", out var trust) && Convert.ToString(trust, CultureInfo.InvariantCulture)?.ToLowerInvariant() is "true" or "yes";
                if (!trusts && !builder.ContainsKey("hostnameincertificate") && !builder.ContainsKey("host name in certificate") && target.Host != "localhost")
                {
                    builder["HostNameInCertificate"] = target.Host;
                }

                break;
            case DatabaseEngines.PostgreSql:
                Remove(builder, s_postgresHost);
                builder.Remove("port");
                builder["Host"] = "127.0.0.1";
                builder["Port"] = port;
                break;
            case DatabaseEngines.MySql:
                Remove(builder, s_mySqlHost);
                builder.Remove("port");
                builder["Server"] = "127.0.0.1";
                builder["Port"] = port;
                break;
            default:
                throw new DataTunnelException($"{DatabaseEngines.DisplayName(engine)} databases are files and don't go through a tunnel.");
        }

        return builder.ConnectionString;
    }

    private static DbConnectionStringBuilder Builder(string connectionString)
    {
        try
        {
            return new DbConnectionStringBuilder { ConnectionString = connectionString };
        }
        catch (ArgumentException ex)
        {
            throw new DataTunnelException("The connection string isn't valid: " + ex.Message);
        }
    }

    private static string? First(DbConnectionStringBuilder builder, string[] keys) =>
        keys.Select(k => builder.TryGetValue(k, out var v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : null).FirstOrDefault(v => v is { Length: > 0 });

    private static void Remove(DbConnectionStringBuilder builder, string[] keys)
    {
        foreach (var key in keys)
        {
            builder.Remove(key);
        }
    }

    private static string NotEmpty(string host) => host.Length > 0 ? host : throw new DataTunnelException("The connection string has no server.");

    private static int ParsePort(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535 ? port
        : throw new DataTunnelException($"'{text.Trim()}' isn't a port.");
}

/// <summary>A service or pod <c>kubectl port-forward</c> can reach, from <c>kubectl get services,pods -o json</c>.</summary>
/// <param name="Resource"><c>svc/postgres</c> or <c>pod/db-0</c>.</param>
/// <param name="Ports">Its TCP ports: a service's ports, a pod's containers' ports.</param>
/// <param name="Status">A pod's phase (<c>Running</c>); null for a service.</param>
public sealed record KubernetesTarget(string Resource, IReadOnlyList<int> Ports, string? Status = null);

/// <summary>
/// The tunnels of the database connections (ADR 0119): one process of the user's own <c>ssh</c> or <c>kubectl</c> per
/// connected connection, started when it connects and ended (with its tree) when it disconnects, is removed, or the IDE
/// exits. A tunnel is ready when the tool says it listens: ssh's <c>Local forwarding listening on</c> (its <c>-v</c>
/// output), kubectl's <c>Forwarding from</c>. Neither is ever given a password: ssh signs in with the user's keys, agent
/// and config, and asks for anything else (a passphrase, an unknown host key) through the shell's askpass
/// (<see cref="RemoteShell.Environment"/>); kubectl uses its kubeconfig. A tunnel that ends by itself raises
/// <see cref="Closed"/>; the connection opens a new one when it is next used.
/// </summary>
public sealed partial class DataTunnels : IAsyncDisposable
{
    private const int FirstPort = 20000;
    private const int LastPort = 32000;
    private const int KeptLines = 12;

    private readonly ConcurrentDictionary<string, Tunnel> _open = new(StringComparer.Ordinal);

    /// <summary>The ssh program (the system OpenSSH client on the search path by default).</summary>
    public string SshProgram { get; set; } = "ssh";

    /// <summary>The kubectl program (on the search path by default).</summary>
    public string KubectlProgram { get; set; } = "kubectl";

    /// <summary>
    /// The port an SSH tunnel listens on here: a free one below every OS's ephemeral range, which outgoing connections
    /// draw from (a port picked there can be taken before ssh binds it). Tests replace it.
    /// </summary>
    public Func<int> PickPort { get; set; } = FreePort;

    /// <summary>A tunnel ended by itself (the connection's id, and what the tool said last).</summary>
    public event EventHandler<DataTunnelClosedEventArgs>? Closed;

    /// <summary>What the tunnels' tools printed (never ssh's debug lines), for the Data output channel.</summary>
    public event EventHandler<string>? Log;

    public bool IsOpen(string id) => _open.ContainsKey(id);

    /// <summary>The local port of <paramref name="id"/>'s tunnel; null when none is open.</summary>
    public int? LocalPort(string id) => _open.TryGetValue(id, out var tunnel) ? tunnel.LocalPort : null;

    /// <summary>
    /// Opens a tunnel for connection <paramref name="id"/> to <paramref name="target"/> (as the SSH host sees it; for
    /// Kubernetes only its port counts) and returns its port on this machine's loopback. An open one of the same kind
    /// and target is reused. Throws <see cref="DataTunnelException"/> with the tool's message when it ends first.
    /// </summary>
    public async Task<int> OpenAsync(string id, DataTunnel tunnel, DatabaseEndpoint target, CancellationToken cancellationToken)
    {
        if (tunnel.Validate() is { } invalid)
        {
            throw new DataTunnelException(invalid);
        }

        if (_open.TryGetValue(id, out var existing))
        {
            if (existing.Spec == tunnel && existing.Target == target && !existing.HasExited)
            {
                return existing.LocalPort;
            }

            await CloseAsync(id).ConfigureAwait(false);
        }

        await Codalus.Rpc.ProcessEnvironment.WhenReadyAsync(cancellationToken).ConfigureAwait(false);
        for (var attempt = 1; ; attempt++)
        {
            var started = Start(id, tunnel, target);
            try
            {
                var port = await started.WaitReadyAsync(cancellationToken).ConfigureAwait(false);
                if (!_open.TryAdd(id, started))
                {
                    // Opened by a call that raced this one: keep that one.
                    started.Kill();
                    return _open[id].LocalPort;
                }

                started.Watch(this);
                return port;
            }
            catch (DataTunnelException ex) when (tunnel.Kind == DataTunnel.Ssh && attempt < 3 && started.PortWasTaken)
            {
                Log?.Invoke(this, $"[tunnel] {ex.Message} Trying another port.");
            }
            catch
            {
                started.Kill();
                throw;
            }
        }
    }

    /// <summary>Ends <paramref name="id"/>'s tunnel (and its tree); nothing when none is open.</summary>
    public Task CloseAsync(string id)
    {
        if (_open.TryRemove(id, out var tunnel))
        {
            tunnel.Kill();
            Log?.Invoke(this, $"[tunnel] Closed {tunnel.Spec.Display}.");
        }

        return Task.CompletedTask;
    }

    /// <summary>The ssh command line of a tunnel from <c>127.0.0.1:<paramref name="localPort"/></c> to <paramref name="target"/>.</summary>
    public static IReadOnlyList<string> SshArguments(DataTunnel tunnel, DatabaseEndpoint target, int localPort)
    {
        var ssh = SshTarget.Parse(tunnel.SshHost) ?? throw new DataTunnelException(tunnel.Validate() ?? "The SSH host isn't valid.");
        var host = target.Host.Contains(':', StringComparison.Ordinal) ? "[" + target.Host + "]" : target.Host;
        List<string> arguments =
        [
            // -N: no command, -T: no terminal, -n: no input; -v for the "listening" line that says it is ready.
            "-N", "-T", "-n", "-v",
            "-o", "ExitOnForwardFailure=yes",
            "-o", "ServerAliveInterval=15",
            "-o", "ServerAliveCountMax=3",
            "-o", "ConnectTimeout=30",
            // Not through a shared connection: its master would listen, not this process, which then says nothing.
            "-o", "ControlPath=none",
            "-L", string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{localPort}:{host}:{target.Port}"),
        ];
        if (ssh.Port is { } port)
        {
            arguments.AddRange(["-p", port.ToString(CultureInfo.InvariantCulture)]);
        }

        arguments.Add(ssh.User is null ? ssh.Host : ssh.User + "@" + ssh.Host);
        return arguments;
    }

    /// <summary>The kubectl command line of a tunnel to <paramref name="remotePort"/> of the tunnel's resource; kubectl picks the local port.</summary>
    public static IReadOnlyList<string> KubectlArguments(DataTunnel tunnel, int remotePort)
    {
        var arguments = KubectlScope(tunnel.Context, tunnel.Namespace);
        arguments.AddRange(["port-forward", "--address", "127.0.0.1", tunnel.Resource!.Trim(), ":" + remotePort.ToString(CultureInfo.InvariantCulture)]);
        return arguments;
    }

    private static List<string> KubectlScope(string? context, string? ns)
    {
        List<string> arguments = [];
        if (context?.Trim() is { Length: > 0 } c)
        {
            arguments.AddRange(["--context", c]);
        }

        if (ns?.Trim() is { Length: > 0 } n)
        {
            arguments.AddRange(["--namespace", n]);
        }

        return arguments;
    }

    /// <summary>The services and pods of a namespace (kubectl's current context and namespace when not given), services first.</summary>
    public async Task<IReadOnlyList<KubernetesTarget>> ListKubernetesTargetsAsync(string? context, string? ns, CancellationToken cancellationToken)
    {
        var arguments = KubectlScope(context, ns);
        arguments.AddRange(["get", "services,pods", "--output", "json"]);
        var (exitCode, output, error) = await RunAsync(KubectlProgram, arguments, cancellationToken).ConfigureAwait(false);
        if (exitCode != 0)
        {
            throw new DataTunnelException(Summary(error, $"kubectl ended with exit code {exitCode.ToString(CultureInfo.InvariantCulture)}."));
        }

        return ParseKubernetesTargets(output);
    }

    /// <summary>Reads <c>kubectl get services,pods -o json</c>: a <c>List</c> of services and pods.</summary>
    public static IReadOnlyList<KubernetesTarget> ParseKubernetesTargets(string json)
    {
        var result = new List<KubernetesTarget>();
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return result;
            }

            foreach (var item in items.EnumerateArray())
            {
                var kind = item.TryGetProperty("kind", out var k) ? k.GetString() : null;
                var name = item.TryGetProperty("metadata", out var metadata) && metadata.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (name is null || !item.TryGetProperty("spec", out var spec))
                {
                    continue;
                }

                var ports = new List<int>();
                void AddPorts(JsonElement owner, string property)
                {
                    if (owner.TryGetProperty("ports", out var list) && list.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var p in list.EnumerateArray())
                        {
                            var tcp = !p.TryGetProperty("protocol", out var protocol) || protocol.GetString() is null or "TCP";
                            if (tcp && p.TryGetProperty(property, out var number) && number.TryGetInt32(out var value))
                            {
                                ports.Add(value);
                            }
                        }
                    }
                }

                if (kind == "Service")
                {
                    AddPorts(spec, "port");
                    result.Add(new KubernetesTarget("svc/" + name, [.. ports.Distinct()]));
                }
                else if (kind == "Pod")
                {
                    if (spec.TryGetProperty("containers", out var containers) && containers.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var container in containers.EnumerateArray())
                        {
                            AddPorts(container, "containerPort");
                        }
                    }

                    var phase = item.TryGetProperty("status", out var status) && status.TryGetProperty("phase", out var ph) ? ph.GetString() : null;
                    result.Add(new KubernetesTarget("pod/" + name, [.. ports.Distinct()], phase));
                }
            }
        }
        catch (JsonException ex)
        {
            throw new DataTunnelException("kubectl's answer isn't JSON: " + ex.Message);
        }

        return [.. result.OrderBy(t => t.Resource.StartsWith("svc/", StringComparison.Ordinal) ? 0 : 1).ThenBy(t => t.Resource, StringComparer.Ordinal)];
    }

    // ------------------------------------------------------------------ processes

    private Tunnel Start(string id, DataTunnel tunnel, DatabaseEndpoint target)
    {
        var localPort = tunnel.Kind == DataTunnel.Ssh ? PickPort() : 0;
        var (program, arguments) = tunnel.Kind == DataTunnel.Ssh
            ? (SshProgram, SshArguments(tunnel, target, localPort))
            : (KubectlProgram, KubectlArguments(tunnel, target.Port));
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (tunnel.Kind == DataTunnel.Ssh)
        {
            foreach (var (name, value) in RemoteShell.Environment)
            {
                start.Environment[name] = value;
            }
        }

        Log?.Invoke(this, $"[tunnel] {program} {string.Join(' ', arguments)}");
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new DataTunnelException($"{program} didn't start.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new DataTunnelException(tunnel.Kind == DataTunnel.Ssh
                ? $"ssh wasn't found ({ex.Message}). Install the OpenSSH client."
                : $"kubectl wasn't found ({ex.Message}). Install kubectl and make sure it is on the search path.");
        }

        process.StandardInput.Close();
        var started = new Tunnel(id, tunnel, target, process, localPort, line => Log?.Invoke(this, "[tunnel] " + line));
        started.Read();
        return started;
    }

    private void OnExited(Tunnel tunnel)
    {
        // Only a tunnel still in use is reported: one that was closed, or replaced, ended on purpose.
        if (_open.TryGetValue(tunnel.Id, out var current) && ReferenceEquals(current, tunnel) && _open.TryRemove(new KeyValuePair<string, Tunnel>(tunnel.Id, tunnel)))
        {
            var message = tunnel.ExitMessage();
            Log?.Invoke(this, $"[tunnel] {tunnel.Spec.Display} ended: {message}");
            Closed?.Invoke(this, new DataTunnelClosedEventArgs(tunnel.Id, message));
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        await Codalus.Rpc.ProcessEnvironment.WhenReadyAsync(cancellationToken).ConfigureAwait(false);
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new DataTunnelException($"{program} didn't start.");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new DataTunnelException($"{Path.GetFileNameWithoutExtension(program)} wasn't found ({ex.Message}).");
        }

        using (process)
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                ProcessTree.Kill(process);
                throw;
            }

            return (process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
    }

    private static string Summary(string error, string fallback)
    {
        var lines = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? fallback : string.Join(' ', lines.TakeLast(3));
    }

    private static int FreePort()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var port = Random.Shared.Next(FirstPort, LastPort);
            try
            {
                using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                probe.Bind(new IPEndPoint(IPAddress.Loopback, port));
                return port;
            }
            catch (SocketException)
            {
                // In use: another one.
            }
        }

        throw new DataTunnelException($"No free port between {FirstPort} and {LastPort} for the tunnel.");
    }

    public ValueTask DisposeAsync()
    {
        foreach (var id in _open.Keys.ToList())
        {
            if (_open.TryRemove(id, out var tunnel))
            {
                tunnel.Kill();
            }
        }

        return ValueTask.CompletedTask;
    }

    [GeneratedRegex(@"Local forwarding listening on (?:127\.0\.0\.1|localhost) port (?<port>\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex SshListening();

    [GeneratedRegex(@"^Forwarding from 127\.0\.0\.1:(?<port>\d+) ->", RegexOptions.CultureInvariant)]
    private static partial Regex KubectlForwarding();

    [GeneratedRegex(@"Address already in use|cannot listen to port|Could not request local forwarding", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PortTaken();

    /// <summary>A tunnel's process: its output read to the end (ssh's debug lines dropped), the last lines kept for messages.</summary>
    private sealed class Tunnel(string id, DataTunnel spec, DatabaseEndpoint target, Process process, int localPort, Action<string> log)
    {
        private readonly TaskCompletionSource<int> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Queue<string> _lines = new();
        private Task _reading = Task.CompletedTask;

        public string Id => id;

        public DataTunnel Spec => spec;

        public DatabaseEndpoint Target => target;

        public int LocalPort { get; private set; } = localPort;

        public bool HasExited => _exitCode is not null || Exited(process);

        private static bool Exited(Process process)
        {
            try
            {
                return process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

        /// <summary>ssh couldn't listen on its port (taken since it was picked): another port may work.</summary>
        public bool PortWasTaken { get; private set; }

        public void Read()
        {
            _reading = Task.WhenAll(ReadAsync(process.StandardOutput), ReadAsync(process.StandardError));
            _ = EndAsync();
        }

        private async Task ReadAsync(StreamReader reader)
        {
            try
            {
                while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
                {
                    OnLine(line);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
            {
            }
        }

        private void OnLine(string line)
        {
            if (spec.Kind == DataTunnel.Ssh)
            {
                if (SshListening().Match(line) is { Success: true } listening)
                {
                    _ready.TrySetResult(int.Parse(listening.Groups["port"].Value, CultureInfo.InvariantCulture));
                }

                if (PortTaken().IsMatch(line))
                {
                    PortWasTaken = true;
                }

                if (line.Contains("Authenticated to ", StringComparison.Ordinal))
                {
                    _ = ProbeAsync();
                }

                if (line.StartsWith("debug", StringComparison.Ordinal) || line.StartsWith("OpenSSH_", StringComparison.Ordinal))
                {
                    return;
                }
            }
            else
            {
                if (KubectlForwarding().Match(line) is { Success: true } forwarding)
                {
                    _ready.TrySetResult(int.Parse(forwarding.Groups["port"].Value, CultureInfo.InvariantCulture));
                    log(line);
                    return;
                }

                if (line.StartsWith("Handling connection for", StringComparison.Ordinal))
                {
                    return;
                }
            }

            lock (_lines)
            {
                _lines.Enqueue(line);
                while (_lines.Count > KeptLines)
                {
                    _lines.Dequeue();
                }
            }

            log(line);
        }

        /// <summary>
        /// Signed in, but no "listening" line yet: an ssh that doesn't print it (another build) would leave the tunnel
        /// waiting, so after a moment the port is tried (with ExitOnForwardFailure, ssh listens right after signing in).
        /// </summary>
        private async Task ProbeAsync()
        {
            await Task.Delay(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            while (!_ready.Task.IsCompleted && !HasExited)
            {
                using var probe = new TcpClient();
                try
                {
                    await probe.ConnectAsync(IPAddress.Loopback, LocalPort).WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                    _ready.TrySetResult(LocalPort);
                    return;
                }
                catch (Exception ex) when (ex is SocketException or TimeoutException or ObjectDisposedException)
                {
                    await Task.Delay(250).ConfigureAwait(false);
                }
            }
        }

        private async Task EndAsync()
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
            // The rest of its output first: the reason it ended is usually its last line.
            await _reading.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _exitCode = process.ExitCode;
            process.Dispose();
            _ready.TrySetException(new DataTunnelException(ExitMessage()));
            Volatile.Read(ref _exited)?.Invoke(this);
        }

        private Action<Tunnel>? _exited;
        private int? _exitCode;

        public void Watch(DataTunnels owner)
        {
            Volatile.Write(ref _exited, owner.OnExited);
            if (_exitCode is not null)
            {
                owner.OnExited(this);
            }
        }

        public async Task<int> WaitReadyAsync(CancellationToken cancellationToken)
        {
            LocalPort = await _ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return LocalPort;
        }

        public string ExitMessage()
        {
            string[] lines;
            lock (_lines)
            {
                lines = [.. _lines.Where(l => l.Trim().Length > 0)];
            }

            var program = spec.Kind == DataTunnel.Ssh ? "ssh" : "kubectl";
            var code = _exitCode?.ToString(CultureInfo.InvariantCulture) ?? "?";
            if (lines.Length == 0)
            {
                return $"{program} ended (exit code {code}).";
            }

            var said = string.Join(' ', lines.TakeLast(3).Select(l => l.Trim()));
            return said.StartsWith(program + ":", StringComparison.OrdinalIgnoreCase) ? said : $"{program}: {said}";
        }

        public void Kill()
        {
            if (_exitCode is not null)
            {
                return;
            }

            try
            {
                if (!process.HasExited)
                {
                    ProcessTree.Kill(process);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
            }
        }
    }
}

/// <summary>A connection's tunnel ended by itself.</summary>
public sealed class DataTunnelClosedEventArgs(string id, string message) : EventArgs
{
    public string Id { get; } = id;

    public string Message { get; } = message;
}
