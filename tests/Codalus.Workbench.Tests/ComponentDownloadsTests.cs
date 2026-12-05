using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Codalus.Tests;
using Codalus.Workbench.Components;
using Codalus.Workbench.Debugging;

namespace Codalus.Workbench.Tests;

/// <summary>
/// Issue #663, ADR 0119: the parts a package names instead of carrying them. The package's index names each release
/// asset with its SHA-256; a part is downloaded after one question for all a feature needs, checked, and unpacked into
/// the cache; an asset downloaded by hand is imported by its checksum; an update downloads the new version's parts
/// before its restart, and the old version's are removed after it. A mock server stands in for the release.
/// </summary>
public sealed class ComponentDownloadsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "codalus-component-downloads-" + Guid.NewGuid().ToString("N"));

    private static readonly JsonSerializerOptions s_json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ComponentDownloadsTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Cache => Path.Combine(_root, "cache");

    /// <summary>An asset as eng/package-components.sh makes it: one top folder with the part's files in it.</summary>
    private static byte[] Archive(string top, params (string Name, string Text)[] files)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax))
        {
            foreach (var (name, text) in files)
            {
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, top + "/" + name) { DataStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(text)) });
            }
        }

        return buffer.ToArray();
    }

    private static ComponentAsset Asset(string id, string asset, byte[] archive, string baseUrl) =>
        new(id, asset, Convert.ToHexStringLower(SHA256.HashData(archive)), archive.Length, baseUrl + "/releases/" + asset);

    private string Index(string name, params ComponentAsset[] assets)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, JsonSerializer.Serialize(assets, s_json));
        return path;
    }

    private static MockHttpServer Release(params (string Asset, byte[] Archive)[] assets) =>
        new(request => assets.FirstOrDefault(a => request.Path == "/releases/" + a.Asset) is { Archive: { } body } ? new MockHttpResponse(200, body, "application/gzip") : MockHttpResponse.NotFound());

    [Fact]
    public async Task One_question_covers_every_part_a_feature_needs_and_each_is_downloaded_once()
    {
        var server = Archive("codalus-server", ("codalus-server", "the server"));
        var hosts = Archive("hosts", ("lshost/codalus-lshost.dll", "a host"));
        await using var release = Release(("codalus-server-1.2.3-test-rid.tar.gz", server), ("codalus-hosts-1.2.3-portable.tar.gz", hosts));
        using var http = new HttpClient();
        var index = Index("components.json",
            Asset(ComponentIds.Server("test-rid"), "codalus-server-1.2.3-test-rid.tar.gz", server, release.BaseUrl),
            Asset(ComponentIds.RemoteHosts, "codalus-hosts-1.2.3-portable.tar.gz", hosts, release.BaseUrl));
        var questions = new List<(IReadOnlyList<ComponentAsset> Parts, string Purpose)>();
        using var downloads = new ComponentDownloads(Cache, "1.2.3", http, index)
        {
            Consent = (parts, purpose, _) => { questions.Add((parts, purpose)); return Task.FromResult(true); },
        };

        Assert.True(downloads.Offers(ComponentIds.RemoteHosts));
        Assert.Null(downloads.Installed(ComponentIds.RemoteHosts));
        var folders = await downloads.EnsureAsync([ComponentIds.Server("test-rid"), ComponentIds.RemoteHosts, "not-named"], "Opening a machine", null, Ct);

        var question = Assert.Single(questions);
        Assert.Equal("Opening a machine", question.Purpose);
        Assert.Equal([ComponentIds.Server("test-rid"), ComponentIds.RemoteHosts], question.Parts.Select(p => p.Id));
        Assert.Equal(Path.Combine(Cache, "codalus-components", "codalus-server-1.2.3-test-rid"), folders[ComponentIds.Server("test-rid")]);
        Assert.Equal("the server", await File.ReadAllTextAsync(Path.Combine(folders[ComponentIds.Server("test-rid")], "codalus-server"), Ct));
        Assert.Equal("a host", await File.ReadAllTextAsync(Path.Combine(folders[ComponentIds.RemoteHosts], "lshost", "codalus-lshost.dll"), Ct));
        Assert.Equal("1.2.3", await File.ReadAllTextAsync(Path.Combine(folders[ComponentIds.RemoteHosts], ComponentDownloads.VersionFile), Ct));
        Assert.DoesNotContain("not-named", folders.Keys);

        // The second time they are here: nothing is asked, and the release isn't either.
        var requests = release.Requests.Count;
        var again = await downloads.EnsureAsync([ComponentIds.Server("test-rid"), ComponentIds.RemoteHosts], "Opening a machine", null, Ct);
        Assert.Equal(folders.Values.Order(), again.Values.Order());
        Assert.Single(questions);
        Assert.Equal(requests, release.Requests.Count);
        Assert.Equal([ComponentIds.Server("test-rid"), ComponentIds.RemoteHosts], downloads.InstalledIds());
    }

    [Fact]
    public async Task A_declined_question_downloads_nothing_and_the_feature_falls_back()
    {
        var server = Archive("codalus-server", ("codalus-server", "the server"));
        await using var release = Release(("codalus-server-1.2.3-test-rid.tar.gz", server));
        using var http = new HttpClient();
        var index = Index("components.json", Asset(ComponentIds.Server("test-rid"), "codalus-server-1.2.3-test-rid.tar.gz", server, release.BaseUrl));
        using var downloads = new ComponentDownloads(Cache, "1.2.3", http, index) { Consent = (_, _, _) => Task.FromResult(false) };

        Assert.Empty(await downloads.EnsureAsync([ComponentIds.Server("test-rid")], "Opening a machine", null, Ct));
        Assert.Empty(release.Requests);
        Assert.Null(downloads.Installed(ComponentIds.Server("test-rid")));
    }

    [Fact]
    public async Task A_part_that_isnt_the_one_the_package_named_is_refused_and_left_out()
    {
        var archive = Archive("codalus-debugger", ("codalus-debughost", "the debugger"));
        await using var release = Release(("codalus-debugger-1.2.3-test-rid.tar.gz", archive));
        using var http = new HttpClient();
        var named = Asset(ComponentIds.Debugger("test-rid"), "codalus-debugger-1.2.3-test-rid.tar.gz", archive, release.BaseUrl) with { Sha256 = new string('0', 64) };
        using var downloads = new ComponentDownloads(Cache, "1.2.3", http, Index("components.json", named));

        await Assert.ThrowsAsync<InvalidDataException>(() => downloads.EnsureAsync(ComponentIds.Debugger("test-rid"), null, Ct));
        Assert.Null(downloads.Installed(ComponentIds.Debugger("test-rid")));

        // Through the question, the failure is reported and the part left out, so the feature falls back.
        var lines = new List<string>();
        var progress = new SynchronousProgress(lines.Add);
        Assert.Empty(await downloads.EnsureAsync([ComponentIds.Debugger("test-rid")], "Debugging", progress, Ct));
        Assert.Contains(lines, l => l.Contains("codalus-debugger-1.2.3-test-rid.tar.gz couldn't be downloaded", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_index_that_is_missing_damaged_or_names_unsafe_assets_names_nothing()
    {
        using var none = new ComponentDownloads(Cache, "1.2.3", null, Path.Combine(_root, "missing.json"));
        Assert.Empty(none.Available);
        Assert.False(none.Offers(ComponentIds.RemoteHosts));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => none.EnsureAsync(ComponentIds.RemoteHosts, null, Ct));
        Assert.Contains("names no remote-hosts", error.Message, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(_root, "broken.json"), "{ not json");
        using var broken = new ComponentDownloads(Cache, "1.2.3", null, Path.Combine(_root, "broken.json"));
        Assert.Empty(broken.Available);

        // An asset that would unpack outside the cache, or with no checksum, isn't a part.
        var sha = new string('a', 64);
        using var unsafeIndex = new ComponentDownloads(Cache, "1.2.3", null, Index("unsafe.json",
            new ComponentAsset("a", "../escape.tar.gz", sha, 1, "https://example.invalid/a"),
            new ComponentAsset("b", "b.tar.gz", "not-a-checksum", 1, "https://example.invalid/b"),
            new ComponentAsset("c", "c.zip", sha, 1, "https://example.invalid/c"),
            new ComponentAsset("d", "codalus-d-1.2.3-x.tar.gz", sha, 1, "https://example.invalid/d")));
        Assert.Equal(["d"], unsafeIndex.Available.Select(a => a.Id));
    }

    [Fact]
    public async Task An_asset_downloaded_by_hand_is_imported_by_its_checksum_whatever_its_name()
    {
        var archive = Archive("codalus-debugger", ("codalus-debughost", "the debugger"));
        var index = Index("components.json", Asset(ComponentIds.Debugger("test-rid"), "codalus-debugger-1.2.3-test-rid.tar.gz", archive, "https://example.invalid"));
        using var downloads = new ComponentDownloads(Cache, "1.2.3", null, index);
        var file = Path.Combine(_root, "renamed by the browser (1).tar.gz");
        await File.WriteAllBytesAsync(file, archive, Ct);

        Assert.Equal(ComponentIds.Debugger("test-rid"), await downloads.ImportAsync(file, Ct));
        Assert.Equal("the debugger", await File.ReadAllTextAsync(Path.Combine(downloads.Installed(ComponentIds.Debugger("test-rid"))!, "codalus-debughost"), Ct));

        // Another version's asset isn't this install's: it is refused, and nothing is unpacked.
        var other = Path.Combine(_root, "other.tar.gz");
        await File.WriteAllBytesAsync(other, Archive("codalus-debugger", ("codalus-debughost", "another build")), Ct);
        Assert.Null(await downloads.ImportAsync(other, Ct));
    }

    [Fact]
    public async Task The_debugger_bundles_of_this_machine_are_parts_too()
    {
        var archive = Archive("codalus-debugger", ("codalus-debughost.exe", "the debugger"));
        await using var release = Release(("codalus-debugger-1.2.3-win-test.tar.gz", archive));
        using var http = new HttpClient();
        using var downloads = new ComponentDownloads(Cache, "1.2.3", http, Index("components.json", Asset(ComponentIds.Debugger("win-test"), "codalus-debugger-1.2.3-win-test.tar.gz", archive, release.BaseUrl)));
        var bundles = new DebuggerComponents(downloads);

        Assert.True(bundles.Offers("win-test"));
        Assert.Null(bundles.Installed("win-test"));
        var path = await bundles.EnsureAsync("win-test", null, Ct);
        Assert.Equal(Path.Combine(Cache, "codalus-components", "codalus-debugger-1.2.3-win-test", "codalus-debughost.exe"), path);
        Assert.Equal(path, bundles.Installed("win-test"));
        Assert.Equal(archive.Length, bundles.Asset("win-test")!.Size);
    }

    [Fact]
    public async Task An_update_downloads_the_new_versions_parts_before_its_restart_and_the_old_ones_go_after_it()
    {
        var old = Archive("codalus-server", ("codalus-server", "1.2.3"));
        var next = Archive("codalus-server", ("codalus-server", "1.3.0"));
        var hosts = Archive("hosts", ("lshost/codalus-lshost.dll", "1.3.0"));
        await using var release = Release(("codalus-server-1.2.3-test-rid.tar.gz", old), ("codalus-server-1.3.0-test-rid.tar.gz", next), ("codalus-hosts-1.3.0-portable.tar.gz", hosts));
        using var http = new HttpClient();
        using var running = new ComponentDownloads(Cache, "1.2.3", http, Index("old.json", Asset(ComponentIds.Server("test-rid"), "codalus-server-1.2.3-test-rid.tar.gz", old, release.BaseUrl)));
        await running.EnsureAsync(ComponentIds.Server("test-rid"), null, Ct);

        // The update's package names the new builds; only the parts downloaded here are fetched, and nothing is asked.
        var package = Path.Combine(_root, "Codalus-1.3.0-full.nupkg");
        var nextIndex = new[]
        {
            Asset(ComponentIds.Server("test-rid"), "codalus-server-1.3.0-test-rid.tar.gz", next, release.BaseUrl),
            Asset(ComponentIds.RemoteHosts, "codalus-hosts-1.3.0-portable.tar.gz", hosts, release.BaseUrl),
        };
        using (var zip = ZipFile.Open(package, ZipArchiveMode.Create))
        {
            await using (var plugin = await zip.CreateEntry("lib/app/plugins/a/components.json").OpenAsync(Ct))
            {
                await plugin.WriteAsync("[]"u8.ToArray(), Ct);
            }

            await using var entry = await zip.CreateEntry("lib/app/components.json").OpenAsync(Ct);
            await JsonSerializer.SerializeAsync(entry, nextIndex, s_json, Ct);
        }

        var read = ComponentDownloads.ReadIndexFromPackage(package);
        Assert.Equal(nextIndex, read);
        using var updating = new ComponentDownloads(Cache, "1.3.0", http, Index("unused.json")) { Consent = (_, _, _) => throw new InvalidOperationException("asked") };
        Assert.Equal(["codalus-server-1.3.0-test-rid.tar.gz"], await updating.PrefetchAsync(read, running.InstalledIds().ToList(), null, Ct));

        // The new version starts, and removes the old version's parts; its own and a newer one's stay.
        using var started = new ComponentDownloads(Cache, "1.3.0", http, Index("new.json", nextIndex));
        Directory.CreateDirectory(Path.Combine(Cache, "codalus-components", "codalus-server-1.4.0-test-rid"));
        await File.WriteAllTextAsync(Path.Combine(Cache, "codalus-components", "codalus-server-1.4.0-test-rid", ComponentDownloads.VersionFile), "1.4.0", Ct);
        Directory.CreateDirectory(Path.Combine(Cache, "codalus-components", "codalus-hosts-1.3.0-portable.staging"));
        var removed = started.RemoveOlderVersions();

        Assert.Equal(2, removed.Count);
        Assert.False(Directory.Exists(Path.Combine(Cache, "codalus-components", "codalus-server-1.2.3-test-rid")));
        Assert.Equal("1.3.0", await File.ReadAllTextAsync(Path.Combine(started.Installed(ComponentIds.Server("test-rid"))!, "codalus-server"), Ct));
        Assert.True(Directory.Exists(Path.Combine(Cache, "codalus-components", "codalus-server-1.4.0-test-rid")));
    }

    private sealed class SynchronousProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }
}
