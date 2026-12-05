using Codalus.Workbench.Components;
using Codalus.Workbench.Debugging.Remote;

namespace Codalus.Workbench.Debugging;

/// <summary>
/// The Codalus debugger's bundles for programs that this machine's own debugger can't debug (M58b, ADR 0094), which a
/// package names as parts to download (ADR 0119) instead of carrying them:
/// <list type="bullet">
/// <item><c>osx-x64</c>: x64 programs on Apple silicon (.NET 5 and earlier under Rosetta 2), which an x64 debugger debugs;</item>
/// <item><c>win-x86</c>: 32-bit .NET Framework programs, which a 32-bit debugger debugs.</item>
/// </list>
/// A bundle is <c>codalus-debughost</c> with its own .NET runtime (<see cref="ComponentIds.Debugger"/>). A bundle in
/// <c>CODALUS_DEBUGGER_OSX_X64</c> (or <c>_WIN_X86</c>; a folder) or a source checkout's
/// <c>.work/codalus-debugger-&lt;platform&gt;</c> (<c>eng/get-codalus-debugger.sh</c>) is used as it is.
/// </summary>
public sealed class DebuggerComponents(ComponentDownloads downloads)
{
    public const string X64OnAppleSilicon = "osx-x64";

    public const string X86OnWindows = "win-x86";

    /// <summary>Only the bundles that are here already (a variable's, a checkout's, or one in <paramref name="cacheFolder"/>): tests and tools.</summary>
    public DebuggerComponents(string cacheFolder)
        : this(new ComponentDownloads(cacheFolder, "0"))
    {
    }

    public ComponentDownloads Downloads { get; } = downloads;

    private static string Executable(string platform) => platform.StartsWith("win-", StringComparison.Ordinal) ? "codalus-debughost.exe" : RemoteDebuggers.CodalusExecutable;

    /// <summary>
    /// The bundle's debugger on this machine when it is here already: the variable's or the checkout's, else the
    /// downloaded one. Null when it has to be downloaded first (<see cref="EnsureAsync"/>), or can't be.
    /// </summary>
    public string? Installed(string platform)
    {
        if (Local(platform) is { } local)
        {
            return local;
        }

        return Downloads.Installed(ComponentIds.Debugger(platform)) is { } folder && Path.Combine(folder, Executable(platform)) is var path && File.Exists(path) ? path : null;
    }

    /// <summary>The variable's or the checkout's bundle (it isn't a download).</summary>
    private static string? Local(string platform)
    {
        var candidates = new List<string>();
        if (Environment.GetEnvironmentVariable("CODALUS_DEBUGGER_" + platform.Replace('-', '_').ToUpperInvariant()) is { Length: > 0 } fromEnv)
        {
            candidates.Add(fromEnv);
        }

        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Codalus.slnx")))
            {
                candidates.Add(Path.Combine(directory.FullName, ".work", "codalus-debugger-" + platform));
                break;
            }
        }

        return candidates.Select(c => Path.Combine(c, Executable(platform))).FirstOrDefault(File.Exists);
    }

    /// <summary>Whether <paramref name="platform"/>'s bundle is here or can be downloaded.</summary>
    public bool Offers(string platform) => Installed(platform) is not null || Downloads.Offers(ComponentIds.Debugger(platform));

    /// <summary>The release asset of <paramref name="platform"/>'s bundle, when this install names one.</summary>
    public ComponentAsset? Asset(string platform) => Downloads.Find(ComponentIds.Debugger(platform));

    /// <summary>
    /// The bundle's debugger for <paramref name="platform"/>, downloaded and unpacked first when it isn't here (asks
    /// nothing: the caller has). Throws <see cref="InvalidOperationException"/> when this install offers none for the
    /// platform, and <see cref="InvalidDataException"/> when the asset has no debugger in it.
    /// </summary>
    public async Task<string> EnsureAsync(string platform, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (Installed(platform) is { } installed)
        {
            return installed;
        }

        var folder = await Downloads.EnsureAsync(ComponentIds.Debugger(platform), progress, cancellationToken).ConfigureAwait(false);
        var path = Path.Combine(folder, Executable(platform));
        return File.Exists(path) ? path : throw new InvalidDataException($"The Codalus debugger's bundle for {platform} has no {Executable(platform)}.");
    }
}
