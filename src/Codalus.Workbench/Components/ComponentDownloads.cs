using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Node;
using Codalus.Workbench.Updates;

namespace Codalus.Workbench.Components;

/// <summary>
/// A part of Codalus IDE that a package doesn't carry but names, so it can be downloaded when a feature first needs it
/// (issue #663, ADR 0119): its id, the release asset, the asset's SHA-256 and size, and where it is downloaded from.
/// </summary>
/// <param name="Id">Its id, stable across versions (<see cref="ComponentIds"/>).</param>
/// <param name="Asset">The release asset's file name: a <c>.tar.gz</c> with one top folder.</param>
/// <param name="Sha256">The asset's SHA-256, lower-case hex.</param>
/// <param name="Size">The asset's size in bytes.</param>
/// <param name="Url">Where the asset is downloaded from: the release of the version that names it.</param>
public sealed record ComponentAsset(string Id, string Asset, string Sha256, long Size, string Url);

/// <summary>The ids of the parts that packages name instead of carrying (ADR 0119).</summary>
public static class ComponentIds
{
    /// <summary>The build, C#, markup and plugin hosts built portable (IL, no ReadyToRun), for a remote machine of another platform.</summary>
    public const string RemoteHosts = "remote-hosts";

    /// <summary>The remote server, self-contained, for a remote platform (<c>linux-x64</c>, <c>linux-arm64</c>).</summary>
    public static string Server(string platform) => "server-" + platform;

    /// <summary>
    /// The Codalus debugger's bundle for a platform: a remote Linux one, Android's, the in-app debugger for iOS, and the
    /// builds this machine's own debugger can't stand in for (<c>osx-x64</c> on Apple silicon, <c>win-x86</c>).
    /// </summary>
    public static string Debugger(string platform) => "debugger-" + platform;
}

/// <summary>
/// The parts this installation downloads on first use instead of carrying them (issue #663, ADR 0119). The package's
/// <c>components.json</c> (next to the shell; written by <c>eng/package.sh</c>) names each one's release asset with its
/// SHA-256, so a download is checked against what this install was packaged with. A part is unpacked into
/// <c>codalus-components/&lt;asset&gt;/</c> under the cache, one folder per build (the asset's name has the version),
/// whole or not at all: the folder is there only once it is complete. A part can also come from an offline layout
/// (the Components window), from an asset downloaded by hand (<see cref="ImportAsync"/>), or from a folder of assets
/// (<see cref="SourceVariable"/>, or the folder of verified downloads, <c>CODALUS_DOWNLOAD_CACHE</c>).
/// </summary>
public sealed class ComponentDownloads(string cacheFolder, string version, HttpClient? http = null, string? indexPath = null) : IDisposable
{
    public const string IndexFile = "components.json";

    /// <summary>The folder under the cache that holds the parts.</summary>
    public const string FolderName = "codalus-components";

    /// <summary>The file in a part's folder that names the version it was downloaded for (old versions' parts are removed).</summary>
    public const string VersionFile = ".codalus-version";

    /// <summary>
    /// A folder of release assets that a part is taken from, by its file name and checksum, before its release is asked
    /// (CI smoke-tests the installed packages before their release exists; a share of assets on a locked-down network).
    /// </summary>
    public const string SourceVariable = "CODALUS_COMPONENTS_SOURCE";

    private readonly SemaphoreSlim _install = new(1, 1);
    private IReadOnlyList<ComponentAsset>? _available;

    public string CacheFolder { get; } = cacheFolder;

    /// <summary>The running version: the parts' folders of older ones are removed by <see cref="RemoveOlderVersions"/>.</summary>
    public string Version { get; } = version;

    private string IndexPath => indexPath ?? Path.Combine(AppContext.BaseDirectory, IndexFile);

    /// <summary>
    /// Asked before parts are downloaded for a feature: the parts and what they are for. Null agrees (tests, and the
    /// fetch before an update's restart, whose parts were agreed to before).
    /// </summary>
    public Func<IReadOnlyList<ComponentAsset>, string, CancellationToken, Task<bool>>? Consent { get; set; }

    /// <summary>The parts this install can download: none in a source checkout or a package that names none.</summary>
    public IReadOnlyList<ComponentAsset> Available => _available ??= ReadIndex(IndexPath);

    /// <summary>The parts an index names; none when it's missing or damaged.</summary>
    public static IReadOnlyList<ComponentAsset> ReadIndex(string path)
    {
        try
        {
            return File.Exists(path) ? Parse(File.ReadAllBytes(path)) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>The parts an index's bytes name; none when they aren't an index.</summary>
    public static IReadOnlyList<ComponentAsset> Parse(byte[] json)
    {
        try
        {
            return [.. (JsonSerializer.Deserialize(json, ComponentDownloadsJsonContext.Default.ComponentAssetArray) ?? []).Where(IsValid)];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>An entry whose asset is a plain file name and whose checksum is a SHA-256: anything else is ignored.</summary>
    private static bool IsValid(ComponentAsset? asset) =>
        asset is { Id.Length: > 0, Asset.Length: > 0, Sha256.Length: 64, Url.Length: > 0 }
        && asset.Asset == Path.GetFileName(asset.Asset) && asset.Asset.EndsWith(".tar.gz", StringComparison.Ordinal)
        && asset.Asset.Length > ".tar.gz".Length && asset.Sha256.All(char.IsAsciiHexDigitLower);

    /// <summary>
    /// The index in an update's full package (a zip of the new version's files, as Velopack downloads it): the
    /// <c>components.json</c> nearest its root, next to the shell. None when the package names no parts.
    /// </summary>
    public static IReadOnlyList<ComponentAsset> ReadIndexFromPackage(string package)
    {
        using var zip = ZipFile.OpenRead(package);
        var entry = zip.Entries
            .Where(e => e.Name == IndexFile)
            .OrderBy(e => e.FullName.Count(c => c == '/'))
            .FirstOrDefault();
        if (entry is null)
        {
            return [];
        }

        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Parse(buffer.ToArray());
    }

    /// <summary>The part with <paramref name="id"/> this install names, or null.</summary>
    public ComponentAsset? Find(string id) => Available.FirstOrDefault(c => c.Id == id);

    /// <summary>A part's folder under the cache, relative to it (the Components window's and an offline layout's folder).</summary>
    public static string RelativeFolder(ComponentAsset asset) => Path.Combine(FolderName, asset.Asset[..^".tar.gz".Length]);

    /// <summary>The part's folder when it is here and complete; null when it has to be downloaded first, or can't be.</summary>
    public string? Installed(string id) =>
        Find(id) is { } asset && Path.Combine(CacheFolder, RelativeFolder(asset)) is var folder && Directory.Exists(folder) ? folder : null;

    /// <summary>Whether the part is here, or can be downloaded.</summary>
    public bool Offers(string id) => Find(id) is not null;

    /// <summary>
    /// The folders of the parts of <paramref name="ids"/> this install names, downloading the missing ones after one
    /// question for them all (<see cref="Consent"/>, with <paramref name="purpose"/>). A part that is declined, isn't
    /// named, or couldn't be downloaded (the reason goes to <paramref name="progress"/>) is left out, so the feature can
    /// fall back.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>> EnsureAsync(IReadOnlyList<string> ids, string purpose, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var folders = new Dictionary<string, string>(StringComparer.Ordinal);
        var missing = new List<ComponentAsset>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
        {
            if (Installed(id) is { } folder)
            {
                folders[id] = folder;
            }
            else if (Find(id) is { } asset)
            {
                missing.Add(asset);
            }
        }

        if (missing.Count == 0 || (Consent is { } consent && !await consent(missing, purpose, cancellationToken).ConfigureAwait(false)))
        {
            return folders;
        }

        foreach (var asset in missing)
        {
            try
            {
                folders[asset.Id] = await EnsureAsync(asset, progress, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                progress?.Report(Localizer.Format("msg.componentDownloads.couldNotDownload", "{0} couldn't be downloaded: {1}", asset.Asset, ex.Message));
            }
        }

        return folders;
    }

    /// <summary>
    /// The part's folder, downloaded and unpacked first when it isn't here: the release's asset, refused unless its
    /// SHA-256 is the one this install was packaged with. Asks nothing. Throws <see cref="InvalidOperationException"/>
    /// when this install names no such part.
    /// </summary>
    public Task<string> EnsureAsync(string id, IProgress<string>? progress, CancellationToken cancellationToken) =>
        EnsureAsync(Find(id) ?? throw new InvalidOperationException($"This installation names no {id} to download ({IndexFile} doesn't list it)."), progress, cancellationToken);

    /// <summary>Downloads <paramref name="asset"/> into this cache, checked and unpacked; its folder.</summary>
    public async Task<string> EnsureAsync(ComponentAsset asset, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(asset);
        var folder = Path.Combine(CacheFolder, RelativeFolder(asset));
        if (Directory.Exists(folder))
        {
            return folder;
        }

        await _install.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var cacheLock = await CacheLock.AcquireAsync(folder + ".lock", cancellationToken).ConfigureAwait(false);
            if (Directory.Exists(folder))
            {
                return folder;
            }

            var download = folder + ".tar.gz.partial";
            var source = Environment.GetEnvironmentVariable(SourceVariable) is { Length: > 0 } sourceFolder ? sourceFolder : null;
            await VerifiedDownload.FetchAsync(http, new Uri(asset.Url), download, asset.Sha256, asset.Asset, progress, cancellationToken, downloadCache: source).ConfigureAwait(false);
            try
            {
                progress?.Report(Localizer.Format("msg.componentDownloads.unpacking", "Unpacking {0}…", asset.Asset));
                await UnpackAsync(download, folder, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                File.Delete(download);
            }

            return folder;
        }
        finally
        {
            _install.Release();
        }
    }

    /// <summary>
    /// Installs a release asset downloaded by hand (an air-gapped machine): the part of this install's index whose
    /// SHA-256 it has, whatever the file is called. Returns its id, or null when this install names no asset with that
    /// checksum (another version's, or not a part at all).
    /// </summary>
    public async Task<string?> ImportAsync(string file, CancellationToken cancellationToken)
    {
        string sha256;
        await using (var stream = File.OpenRead(file))
        {
            sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }

        if (Available.FirstOrDefault(c => c.Sha256 == sha256) is not { } asset)
        {
            return null;
        }

        var folder = Path.Combine(CacheFolder, RelativeFolder(asset));
        await _install.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var cacheLock = await CacheLock.AcquireAsync(folder + ".lock", cancellationToken).ConfigureAwait(false);
            if (!Directory.Exists(folder))
            {
                await UnpackAsync(file, folder, cancellationToken).ConfigureAwait(false);
            }

            return asset.Id;
        }
        finally
        {
            _install.Release();
        }
    }

    /// <summary>
    /// Unpacks a checked asset into <paramref name="folder"/>: its one top folder becomes it, with the version it is
    /// for, moved into place last so a half-unpacked part is never used.
    /// </summary>
    private async Task UnpackAsync(string archive, string folder, CancellationToken cancellationToken)
    {
        var staging = folder + ".staging";
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }

        Directory.CreateDirectory(staging);
        try
        {
            await using (var file = File.OpenRead(archive))
            await using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                await TarFile.ExtractToDirectoryAsync(gzip, staging, overwriteFiles: true, cancellationToken).ConfigureAwait(false);
            }

            var tops = Directory.GetFileSystemEntries(staging);
            if (tops.Length != 1 || !Directory.Exists(tops[0]))
            {
                throw new InvalidDataException($"{Path.GetFileName(archive)} doesn't have one top folder.");
            }

            await File.WriteAllTextAsync(Path.Combine(tops[0], VersionFile), Version, cancellationToken).ConfigureAwait(false);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            Directory.Move(tops[0], folder);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    /// <summary>The ids of the parts that are here (what an update downloads again for its version).</summary>
    public IReadOnlyList<string> InstalledIds() => [.. Available.Where(c => Installed(c.Id) is not null).Select(c => c.Id)];

    /// <summary>
    /// Before an update's restart (ADR 0119): downloads into this cache the parts of <paramref name="next"/>, the new
    /// version's index (this instance is for that version), whose ids are in <paramref name="ids"/>: those the running
    /// version has downloaded, so the new version starts with them. Asks nothing: they were agreed to already. Returns
    /// the assets downloaded; one that fails is reported and left for its first use.
    /// </summary>
    public async Task<IReadOnlyList<string>> PrefetchAsync(IReadOnlyList<ComponentAsset> next, IReadOnlyCollection<string> ids, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(ids);
        var done = new List<string>();
        foreach (var asset in next.Where(c => ids.Contains(c.Id)))
        {
            try
            {
                await EnsureAsync(asset, progress, cancellationToken).ConfigureAwait(false);
                done.Add(asset.Asset);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                progress?.Report(Localizer.Format("msg.componentDownloads.couldNotDownload", "{0} couldn't be downloaded: {1}", asset.Asset, ex.Message));
            }
        }

        return done;
    }

    /// <summary>
    /// Removes the parts downloaded for versions older than this one (after an update), and the leftovers of
    /// interrupted downloads. A part of this version, or of a newer one another install shares the cache with, stays.
    /// Returns the folders removed.
    /// </summary>
    public IReadOnlyList<string> RemoveOlderVersions()
    {
        var removed = new List<string>();
        var root = Path.Combine(CacheFolder, FolderName);
        if (!Directory.Exists(root))
        {
            return removed;
        }

        var current = Available.Select(c => Path.GetFileName(RelativeFolder(c))).ToHashSet(StringComparer.Ordinal);
        foreach (var folder in Directory.GetDirectories(root))
        {
            var name = Path.GetFileName(folder);
            if (current.Contains(name))
            {
                continue;
            }

            try
            {
                if (name.EndsWith(".staging", StringComparison.Ordinal))
                {
                    Directory.Delete(folder, recursive: true);
                    removed.Add(folder);
                    continue;
                }

                var stamp = Path.Combine(folder, VersionFile);
                if (File.Exists(stamp) && File.ReadAllText(stamp).Trim() is { Length: > 0 } of && ReleaseVersions.Compare(of, Version) < 0)
                {
                    Directory.Delete(folder, recursive: true);
                    removed.Add(folder);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use (a debugger another window runs from it): the next start tries again.
            }
        }

        return removed;
    }

    public void Dispose() => _install.Dispose();
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ComponentAsset[]))]
internal sealed partial class ComponentDownloadsJsonContext : JsonSerializerContext;
