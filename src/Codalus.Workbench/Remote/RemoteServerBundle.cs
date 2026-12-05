using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Codalus.Workbench.Components;
using Codalus.Workbench.Debugging.Remote;
using Codalus.Workbench.Localization;

namespace Codalus.Workbench.Remote;

/// <summary>A folder of the server bundle: its name there and where its files are here.</summary>
public sealed record BundlePart(string Name, string Source);

/// <summary>Where the bundle is on the remote machine, and that machine's platform.</summary>
/// <param name="Folder">The bundle's folder there (absolute).</param>
/// <param name="Platform">A runtime identifier (<c>linux-x64</c>, <c>osx-arm64</c>…), or null for one we don't know.</param>
/// <param name="WslDistribution">The distribution's name when the machine is WSL (<c>WSL_DISTRO_NAME</c>).</param>
public sealed record InstalledServer(string Folder, string? Platform, bool SelfContained, string? WslDistribution, bool Copied)
{
    /// <summary>
    /// The <c>Microsoft.NETCore.App</c> version a framework-dependent server asks for (its runtimeconfig.json): the start
    /// script runs it on a <c>dotnet</c> that has it (<see cref="RemoteServerBundle.StartScript"/>). Null for a
    /// self-contained one.
    /// </summary>
    public string? Runtime { get; init; }

    /// <summary>
    /// The hosts for other platforms weren't downloaded (ADR 0119): the bundle has no build, C#, markup or plugin host,
    /// so projects don't load there. Files and the terminal work.
    /// </summary>
    public bool HostsMissing { get; init; }
}

/// <summary>
/// The version-locked server bundle (M21, ADR 0050): <c>server/</c> (self-contained for the remote platform when this
/// install carries one in <c>remote/&lt;rid&gt;/</c>, else the framework-dependent <c>remote/server/</c>), and the hosts
/// it starts there — <c>buildhost/</c>, <c>lshost/</c>, <c>markuphost/</c> — the same builds the shell runs here. It is
/// copied as a <c>.tar.gz</c> through the user's ssh or wsl.exe (the remote machine needs <c>tar</c>, <c>gzip</c> and
/// <c>sha256sum</c> or <c>shasum</c>, not network access), checked against its SHA-256 there, and kept in
/// <c>~/.codalus-server/&lt;version&gt;/</c> with that checksum, so it is copied again only when the client changes:
/// updates follow the client. Archives are cached here by the files' sizes and times.
/// </summary>
public sealed class RemoteServerBundle(string cacheFolder, string version, IReadOnlyList<BundlePart> hosts, Func<string?, string?> serverFolder, string serverHome = RemoteServerBundle.DefaultHome, ComponentDownloads? downloads = null)
{
    /// <summary>Where bundles live on the remote machine (a shell expression), one folder per version.</summary>
    public const string DefaultHome = "$HOME/.codalus-server";

    /// <summary>The folder name of a version (what a shell expression can hold safely).</summary>
    public string VersionFolder { get; } = new([.. version.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' or '_' ? c : '_')]);

    /// <summary>The runtime identifier of <c>uname -s</c> and <c>uname -m</c>.</summary>
    public static string? Platform(string os, string architecture) => (os, architecture) switch
    {
        ("Linux", "x86_64" or "amd64") => "linux-x64",
        ("Linux", "aarch64" or "arm64") => "linux-arm64",
        ("Darwin", "arm64") => "osx-arm64",
        ("Darwin", "x86_64") => "osx-x64",
        _ => null,
    };

    /// <summary>
    /// The server folder for a platform in this install: <c>remote/&lt;rid&gt;/</c> (self-contained), else
    /// <c>remote/server/</c> (framework-dependent), else <c>CODALUS_SERVER</c>'s folder (development and tests).
    /// </summary>
    public static string? LocateServer(string? platform)
    {
        if (platform is not null && Path.Combine(AppContext.BaseDirectory, "remote", platform) is var native && File.Exists(Path.Combine(native, "codalus-server")))
        {
            return native;
        }

        if (Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } fromEnv)
        {
            return Directory.Exists(fromEnv) ? fromEnv : Path.GetDirectoryName(fromEnv);
        }

        var portable = Path.Combine(AppContext.BaseDirectory, "remote", "server");
        return File.Exists(Path.Combine(portable, "codalus-server.dll")) ? portable : null;
    }

    /// <summary>A framework-dependent server build (<c>codalus-server.dll</c>) or its folder: development and tests.</summary>
    public const string ServerVariable = "CODALUS_SERVER";

    /// <summary>
    /// This machine's platform as <see cref="Platform"/> names a remote one; null on Windows (no remote machine is
    /// Windows) and on others it doesn't know.
    /// </summary>
    public static string? LocalPlatform { get; } =
        OperatingSystem.IsLinux() ? Platform("Linux", UnameArchitecture())
        : OperatingSystem.IsMacOS() ? Platform("Darwin", UnameArchitecture())
        : null;

    private static string UnameArchitecture() => System.Runtime.InteropServices.RuntimeInformation.OSArchitecture switch
    {
        System.Runtime.InteropServices.Architecture.X64 => "x86_64",
        System.Runtime.InteropServices.Architecture.Arm64 => "arm64",
        var other => other.ToString(),
    };

    /// <summary>
    /// A host's portable build in this install, <c>remote/hosts/&lt;name&gt;/</c> (published installs only): IL without
    /// ReadyToRun code, for any platform. Null when the install has none (a development build, whose hosts are IL).
    /// </summary>
    public static string? LocatePortableHost(string name) =>
        Path.Combine(AppContext.BaseDirectory, "remote", "hosts", name) is var folder && Directory.Exists(folder) ? folder : null;

    /// <summary>
    /// The hosts to copy to a <paramref name="remotePlatform"/> machine (issue #596). A published install's hosts are
    /// ReadyToRun for its own platform, and .NET refuses ReadyToRun code of another OS or architecture outright
    /// (<c>BadImageFormatException</c>), so a remote machine of another platform (Windows to a Linux container, WSL
    /// or SSH; x64 to arm64) gets the install's portable build of each host instead, where it has one. The same
    /// platform keeps the ReadyToRun hosts, which start faster.
    /// </summary>
    internal static IReadOnlyList<BundlePart> HostsFor(IReadOnlyList<BundlePart> hosts, string? remotePlatform, string? localPlatform, Func<string, string?> portableHost) =>
        remotePlatform is not null && remotePlatform == localPlatform
            ? hosts
            : [.. hosts.Select(h => portableHost(h.Name) is { } portable ? h with { Source = portable } : h)];

    /// <summary>
    /// Makes sure the bundle is on <paramref name="target"/>: probes its platform and installed checksum, and copies
    /// the bundle when it differs. Returns where it is.
    /// </summary>
    public async Task<InstalledServer> EnsureAsync(RemoteTarget target, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var home = serverHome.TrimEnd('/') + "/" + VersionFolder;
        var probe = await RemoteShell.RunAsync(target, $"d=\"{home}\"; printf 'folder %s\\nsystem %s %s\\nwsl %s\\nbundle %s\\n' \"$d\" \"$(uname -s)\" \"$(uname -m)\" \"$WSL_DISTRO_NAME\" \"$(cat \"$d/.bundle\" 2>/dev/null)\"", cancellationToken).ConfigureAwait(false);
        var fields = probe.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r'))
            .Select(l => (Key: l.Split(' ', 2)[0], Value: l.Contains(' ', StringComparison.Ordinal) ? l.Split(' ', 2)[1].Trim() : string.Empty))
            .GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.Ordinal);
        if (!fields.TryGetValue("folder", out var folder) || !folder.StartsWith('/') || !fields.TryGetValue("system", out var system))
        {
            throw new InvalidOperationException($"Couldn't reach {target.Display}: {RemoteShell.Trim(probe.Error + probe.Output)}");
        }

        var uname = system.Split(' ');
        var platform = uname.Length == 2 ? Platform(uname[0], uname[1]) : null;
        var wsl = fields.GetValueOrDefault("wsl") is { Length: > 0 } distribution ? distribution : null;
        var (server, parts, hostsMissing) = await PartsAsync(platform, target.Display, progress, cancellationToken).ConfigureAwait(false);
        var selfContained = File.Exists(Path.Combine(server, "codalus-server")) && !File.Exists(Path.Combine(server, "codalus-server.dll"));
        var runtime = selfContained ? null : ServerRuntime(server);
        var archive = await ArchiveAsync([new BundlePart("server", server), .. parts], progress, cancellationToken).ConfigureAwait(false);
        if (fields.GetValueOrDefault("bundle") == archive.Sha256)
        {
            return new InstalledServer(folder, platform, selfContained, wsl, Copied: false) { Runtime = runtime, HostsMissing = hostsMissing };
        }

        progress?.Report(Localizer.Format("msg.remoteServerBundle.copyingTheServer", "Copying the Codalus server ({0} MB) to {1}…", archive.Size / (1024 * 1024), target.Display));
        await using var stream = File.OpenRead(archive.Path);
        var install = await RemoteShell.RunAsync(target, InstallScript(home, archive.Sha256), cancellationToken, stream).ConfigureAwait(false);
        var answer = install.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? string.Empty;
        if (answer.StartsWith("checksum ", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"The server bundle arrived damaged on {target.Display}: its SHA-256 is {answer[9..]}, not {archive.Sha256}.");
        }

        return answer.StartsWith("ok ", StringComparison.Ordinal)
            ? new InstalledServer(answer[3..], platform, selfContained, wsl, Copied: true) { Runtime = runtime, HostsMissing = hostsMissing }
            : throw new InvalidOperationException($"Couldn't install the server on {target.Display} (it needs tar, gzip and sha256sum or shasum): {RemoteShell.Trim(install.Error + install.Output)}");
    }

    /// <summary>
    /// The server and the hosts to copy to a <paramref name="platform"/> machine. The server is this install's
    /// self-contained one for the platform, else the downloaded one (ADR 0119), else the framework-dependent one (the
    /// machine then needs .NET; <paramref name="progress"/> says so). A machine of another platform gets the portable
    /// hosts, this install's or the downloaded ones; when the install names them and they weren't downloaded
    /// (declined, offline), the bundle has no hosts and <c>hostsMissing</c> is true. Both downloads are one question.
    /// </summary>
    internal async Task<(string Server, IReadOnlyList<BundlePart> Hosts, bool HostsMissing)> PartsAsync(string? platform, string display, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var located = serverFolder(platform);
        var selfContainedHere = located is not null && File.Exists(Path.Combine(located, "codalus-server")) && !File.Exists(Path.Combine(located, "codalus-server.dll"));
        var serverId = platform is null ? null : ComponentIds.Server(platform);
        var crossPlatform = !(platform is not null && platform == LocalPlatform) && hosts.Any(h => RemoteSession.RemoteHosts.Contains(h.Name));
        var portableHere = RemoteSession.RemoteHosts.Any(h => LocatePortableHost(h) is not null);
        var wanted = new List<string>();
        if (!selfContainedHere && serverId is not null && downloads?.Offers(serverId) == true)
        {
            wanted.Add(serverId);
        }

        var hostsOffered = crossPlatform && !portableHere && downloads?.Offers(ComponentIds.RemoteHosts) == true;
        if (hostsOffered)
        {
            wanted.Add(ComponentIds.RemoteHosts);
        }

        var got = wanted.Count == 0 || downloads is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : await downloads.EnsureAsync(wanted, Localizer.Format("msg.remoteServerBundle.purpose", "Opening {0}", display), progress, cancellationToken).ConfigureAwait(false);
        var server = serverId is not null && got.TryGetValue(serverId, out var downloaded) ? downloaded : located;
        if (server is null)
        {
            throw new InvalidOperationException("The remote server (codalus-server) isn't part of this installation: remote/ next to the shell is missing.");
        }

        if (serverId is not null && wanted.Contains(serverId) && !got.ContainsKey(serverId))
        {
            progress?.Report(Localizer.Format("msg.remoteServerBundle.serverNotDownloaded", "The remote server for {0} isn't downloaded, so {1} gets the one built for .NET, which runs only where .NET is installed (Tools → Components downloads or imports it).", platform!, display));
        }

        if (hostsOffered && !got.ContainsKey(ComponentIds.RemoteHosts))
        {
            progress?.Report(Localizer.Format("msg.remoteServerBundle.hostsNotDownloaded", "The hosts for other platforms aren't downloaded, so projects won't load on {0} (Tools → Components downloads or imports them).", display));
            return (server, [.. hosts.Where(h => !RemoteSession.RemoteHosts.Contains(h.Name))], true);
        }

        var portable = got.TryGetValue(ComponentIds.RemoteHosts, out var hostsFolder)
            ? (Func<string, string?>)(name => LocatePortableHost(name) ?? (Directory.Exists(Path.Combine(hostsFolder, name)) ? Path.Combine(hostsFolder, name) : null))
            : LocatePortableHost;
        return (server, HostsFor(hosts, platform, LocalPlatform, portable), false);
    }

    /// <summary>
    /// Reads the archive from stdin into a temporary folder next to the version's, checks its SHA-256, unpacks it and
    /// moves it into place (a half-copied bundle is never used).
    /// </summary>
    internal static string InstallScript(string home, string sha256) => $$"""
        d="{{home}}"; t="$d.tmp.$$"
        rm -rf "$t" && mkdir -p "$t" && cat > "$t/bundle.tar.gz" || exit 2
        h=$( (sha256sum "$t/bundle.tar.gz" 2>/dev/null || shasum -a 256 "$t/bundle.tar.gz") | cut -d' ' -f1)
        if [ "$h" != "{{sha256}}" ]; then rm -rf "$t"; echo "checksum $h"; exit 3; fi
        tar -xzf "$t/bundle.tar.gz" -C "$t" && rm -f "$t/bundle.tar.gz" || { rm -rf "$t"; exit 4; }
        [ -f "$t/server/codalus-server" ] && chmod +x "$t/server/codalus-server"
        echo "{{sha256}}" > "$t/.bundle" && rm -rf "$d" && mv "$t" "$d" && echo "ok $d"
        """.Replace("\r\n", "\n", StringComparison.Ordinal);

    /// <summary>
    /// The command that runs the installed server on the target: its own executable, or <c>dotnet</c> with its dll,
    /// with <paramref name="mode"/>'s arguments (<c>--stdio</c> by default, or <c>--relay</c> with a session id and a
    /// grace period: words without spaces or quotes).
    /// </summary>
    /// <param name="runtime">
    /// The <c>Microsoft.NETCore.App</c> version the framework-dependent server asks for (<see cref="InstalledServer.Runtime"/>):
    /// the dll runs on the first <c>dotnet</c> that has it or a later one (the server rolls forward to a later major),
    /// looking on <c>PATH</c> in order (<c>~/.dotnet</c> last), then in <c>DOTNET_ROOT</c> and the usual install folders,
    /// not just on the first <c>dotnet</c> on <c>PATH</c>: Homebrew's .NET 10 first on a Mac's <c>PATH</c> can't run a
    /// server built for .NET 11 that <c>~/.dotnet</c> has. When none has it, the first <c>dotnet</c> on <c>PATH</c>
    /// starts it, after a line that says what it needs and where it looked; null: the first <c>dotnet</c> on <c>PATH</c>.
    /// </param>
    public static string StartScript(string folder, IReadOnlyList<string>? mode = null, string? runtime = null)
    {
        var arguments = string.Join(' ', mode ?? ["--stdio"]);
        var choose = runtime is not null && Rpc.FrameworkVersion.TryParse(runtime, out var version)
            ? $$"""
                r="{{version.Text}}"
                codalus_runs() { "$1" --list-runtimes 2>/dev/null | awk -v w="$r" 'function c(v, a) { sub(/-.*/, "", v); split(v, a, "."); return sprintf("%09d.%09d.%09d", a[1], a[2], a[3]) } $1 == "Microsoft.NETCore.App" && (c($2) > c(w) || (c($2) == c(w) && ($2 !~ /-/ || w ~ /-/))) { f = 1 } END { exit !f }'; }
                IFS=:; set -f
                for p in $PATH "$DOTNET_ROOT" /usr/local/share/dotnet /usr/share/dotnet /usr/lib/dotnet /opt/homebrew/opt/dotnet/libexec; do
                  if [ -n "$p" ] && [ -x "$p/dotnet" ] && codalus_runs "$p/dotnet"; then x="$p/dotnet"; break; fi
                done
                unset IFS; set +f
                [ "$x" = dotnet ] && echo "codalus-server needs the .NET runtime Microsoft.NETCore.App $r or later, which no dotnet has on PATH ($PATH), in DOTNET_ROOT (${DOTNET_ROOT:-not set}) or in /usr/local/share/dotnet, /usr/share/dotnet, /usr/lib/dotnet or /opt/homebrew/opt/dotnet/libexec." >&2

                """
            : string.Empty;
        return ($$"""
            [ -f "$HOME/.profile" ] && . "$HOME/.profile" >/dev/null 2>&1 </dev/null
            PATH="$PATH:$HOME/.dotnet"; export PATH
            d="{{folder}}"
            [ -f "$d/server/codalus-server.dll" ] || exec "$d/server/codalus-server" {{arguments}}
            x=dotnet

            """ + choose + $$"""
            exec "$x" "$d/server/codalus-server.dll" {{arguments}}
            """).Replace("\r\n", "\n", StringComparison.Ordinal);
    }

    /// <summary>The <c>Microsoft.NETCore.App</c> version a framework-dependent server in <paramref name="folder"/> asks for; null when its runtimeconfig.json doesn't say.</summary>
    internal static string? ServerRuntime(string folder) =>
        Rpc.RuntimeConfig.Read(Path.Combine(folder, "codalus-server.runtimeconfig.json"), _ => null)?.Frameworks
            .FirstOrDefault(f => f.Name == Rpc.FrameworkReference.NetCoreApp)?.Version.Text;

    /// <summary>The bundle's archive (cached by its files' names, sizes and times) and its SHA-256.</summary>
    public async Task<(string Path, string Sha256, long Size)> ArchiveAsync(IReadOnlyList<BundlePart> parts, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var files = parts
            .SelectMany(part => Directory.EnumerateFiles(part.Source, "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                .Select(f => (Name: part.Name + "/" + Path.GetRelativePath(part.Source, f).Replace('\\', '/'), File: new FileInfo(f))))
            .OrderBy(f => f.Name, StringComparer.Ordinal)
            .ToList();
        var fingerprint = new StringBuilder(VersionFolder);
        foreach (var (name, file) in files)
        {
            fingerprint.Append('\n').Append(name).Append(' ').Append(file.Length.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture));
        }

        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint.ToString())))[..16];
        var folder = Path.Combine(cacheFolder, "remote-server");
        var path = Path.Combine(folder, key + ".tar.gz");
        var sumFile = path + ".sha256";
        if (File.Exists(path) && File.Exists(sumFile))
        {
            return (path, (await File.ReadAllTextAsync(sumFile, cancellationToken).ConfigureAwait(false)).Trim(), new FileInfo(path).Length);
        }

        progress?.Report(Localizer.Get("msg.remoteServerBundle.packingTheServer", "Packing the Codalus server…"));
        Directory.CreateDirectory(folder);
        var temporary = path + "." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + ".tmp";
        await using (var file = File.Create(temporary))
        await using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
        await using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: false))
        {
            foreach (var (name, info) in files)
            {
                await using var data = info.OpenRead();
                var executable = name.EndsWith("/codalus-server", StringComparison.Ordinal) || !Path.HasExtension(name);
                var entry = new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data, Mode = executable ? Executable : Regular };
                await tar.WriteEntryAsync(entry, cancellationToken).ConfigureAwait(false);
            }
        }

        string sha256;
        await using (var file = File.OpenRead(temporary))
        {
            sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, cancellationToken).ConfigureAwait(false));
        }

        File.Move(temporary, path, overwrite: true);
        await File.WriteAllTextAsync(sumFile, sha256, cancellationToken).ConfigureAwait(false);

        // Older archives of this cache are of older builds.
        foreach (var old in Directory.EnumerateFiles(folder, "*.tar.gz").Where(f => !string.Equals(f, path, StringComparison.Ordinal)))
        {
            TryDelete(old);
            TryDelete(old + ".sha256");
        }

        return (path, sha256, new FileInfo(path).Length);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private const UnixFileMode Regular = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    private const UnixFileMode Executable = Regular | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
}
