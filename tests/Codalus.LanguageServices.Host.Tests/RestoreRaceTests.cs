using Codalus.LanguageServices.Protocol;
using Codalus.Rpc;
using Codalus.Workbench.Languages;
using Codalus.Workbench.Projects;

namespace Codalus.LanguageServices.Host.Tests;

/// <summary>
/// A solution whose first design-time builds run before the restore has brought the reference pack (the smoke test's VB
/// step on the CI runners, whose SDK 11 gets .NET 10's reference pack from NuGet): the projects load without their
/// framework, and a completion asked then must not leave Roslyn's providers disabled once the restore lands.
/// It runs alone, after the parallel tests: its restore downloads .NET 10's reference pack, and on the Windows runner
/// it didn't finish within its 2 minutes while WinUIXamlTests' fixture restored the Windows App SDK's packages (about
/// 1 GB) next to it (it passed there until those tests joined this assembly).
/// </summary>
[CollectionDefinition(nameof(RestoreRaceTests), DisableParallelization = true)]
public sealed class RestoreRaceTestsAlone;

/// <inheritdoc cref="RestoreRaceTestsAlone"/>
[Collection(nameof(RestoreRaceTests))]
public sealed class RestoreRaceTests
{
    [Fact]
    public async Task Completion_asked_before_the_framework_arrives_works_once_it_does()
    {
        var root = Path.Combine(Codalus.Platform.RealPath.Resolve(Path.GetTempPath()), "codalus-race-" + Guid.NewGuid().ToString("N"));
        var fixture = RepoPaths.CopyFixture("VisualBasic", root);

        // No targeting packs next to the SDK: the reference pack comes from the restore, as on a fresh CI runner.
        var packs = Path.Combine(root, ".packs");
        Directory.CreateDirectory(packs);
        async Task<IReadOnlyDictionary<string, string>?> Environment(string directory, CancellationToken ct) =>
            new Dictionary<string, string>(await BuildHostRuntime.EnvironmentAsync(directory, ct) ?? new Dictionary<string, string>()) { ["NETCoreTargetingPackRoot"] = packs, ["AllowMissingPrunePackageData"] = "true" };

        var policy = new SupervisionPolicy { InitialBackoff = TimeSpan.FromMilliseconds(50) };
        var log = new List<string>();
        // Each line with the seconds since the test started: a restore that doesn't finish shows where its time went.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Add(string line)
        {
            lock (log)
            {
                log.Add($"[{clock.Elapsed.TotalSeconds,6:F1}s] {line}");
            }
        }

        await using var solutions = new SolutionService(() => RepoPaths.BuildHostAssembly, policy, Environment);
        var registry = new LanguageServiceRegistry();
        registry.Register(new LanguageServiceDescriptor("csharp", "C#", [".cs"], "C#", () => ProcessLaunchInfo.FromPath(RepoPaths.HostAssembly)) { Languages = ["csharp", "vb"], MoreProjectLanguages = ["VB"] });
        await using var languages = new LanguageService(registry, solutions, policy);
        languages.Log += (_, line) => Add(line);
        solutions.Log += (_, line) => Add("[build] " + line);
        solutions.RestoreOutput += (_, line) => Add("[restore] " + line);
        try
        {
            var ct = TestContext.Current.CancellationToken;
            await solutions.OpenAsync(Path.Combine(fixture, "VisualBasic.slnx"), trusted: true, restore: false, ct);
            await LanguageFixture.WaitUntilAsync(() => solutions.Progress is { Completed: true } && languages.Status("csharp") is { State: WorkspaceStates.Ready, Projects: 4 });
            var console = Path.Combine(fixture, "VbConsole", "VbConsole.vbproj");
            Assert.False(VbRuntime(solutions, console), "The first load was meant to be without the framework.");

            var program = Path.Combine(fixture, "VbConsole", "Program.vb");
            var text = await File.ReadAllTextAsync(program, ct);
            await languages.OpenAsync(new LanguageDocument(program, "vb", () => (text, 1)));
            var offset = text.IndexOf("Console.WriteLine(formatter.Format(", StringComparison.Ordinal) + "Console.WriteLine(formatter.".Length;
            var line = text[..offset].Count(c => c == '\n');
            var position = new Position(line, offset - (text.LastIndexOf('\n', offset - 1) + 1));
            async Task<string[]> LabelsAsync()
            {
                var client = await languages.ClientAsync("csharp") ?? throw new InvalidOperationException("The C# service isn't running.");
                var list = await client.CompletionAsync(DocumentUris.FromPath(program), position, new CompletionContext(CompletionTriggerKind.Invoked, null), ct);
                return [.. list?.Items.Select(i => i.Label) ?? []];
            }

            // Asked while the project has no framework: nothing yet (Roslyn's providers would throw here and be disabled).
            Assert.DoesNotContain("Currency", await LabelsAsync());
            var hoverAt = new Position(line, position.Character - 2);
            var client0 = await languages.ClientAsync("csharp");
            Assert.Null(await client0!.HoverAsync(DocumentUris.FromPath(program), hoverAt, ct));

            Add("[test] restore asked");
            await solutions.RestoreAsync(null, ct);
            try
            {
                await LanguageFixture.WaitUntilAsync(() => VbRuntime(solutions, console), TimeSpan.FromMinutes(2));
            }
            catch (Xunit.Sdk.XunitException)
            {
                // The restore printed nothing for VbConsole within 2 minutes on the Windows runner, the runner idle a minute
                // into it (run 46922604842): what it downloads (.NET 10's reference pack, and the app host pack for the Exe)
                // says whether it was still fetching them from nuget.org.
                string[] lines;
                lock (log)
                {
                    lines = [.. log.TakeLast(30)];
                }

                Assert.Fail($"No framework after the restore ({solutions.RestoreState}, {clock.Elapsed.TotalSeconds:F1}s):\n" + string.Join('\n', lines) + "\n" + RestoreState(fixture));
            }

            var labels = Array.Empty<string>();
            for (var attempt = 0; attempt < 60 && !labels.Contains("Currency"); attempt++)
            {
                labels = await LabelsAsync();
                if (!labels.Contains("Currency"))
                {
                    await Task.Delay(1000, ct);
                }
            }

            Assert.True(labels.Contains("Currency"), "formatter. didn't complete PriceFormatter's members:\n" + string.Join('\n', log.TakeLast(20)));
            Assert.Contains("PriceFormatter", (await (await languages.ClientAsync("csharp"))!.HoverAsync(DocumentUris.FromPath(program), hoverAt, ct))?.Contents.Value, StringComparison.Ordinal);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// Each project's assets file, and the packs the restore downloads in the NuGet packages folder: complete once
    /// <c>.nupkg.metadata</c> is there (NuGet writes it last), still being fetched or extracted while only part is.
    /// </summary>
    private static string RestoreState(string fixture)
    {
        var lines = new List<string>();
        foreach (var project in Directory.EnumerateFiles(fixture, "*.??proj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var assets = Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json");
            lines.Add($"[state] {Path.GetFileName(project)}: " + (File.Exists(assets) ? $"assets file written {File.GetLastWriteTimeUtc(assets):HH:mm:ss.f} UTC" : "no assets file"));
        }

        var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        foreach (var id in new[] { "microsoft.netcore.app.ref", "microsoft.netcore.app.host." + System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier })
        {
            var folder = Path.Combine(packages, id);
            var versions = Directory.Exists(folder) ? Directory.GetDirectories(folder).Where(v => Path.GetFileName(v).StartsWith("10.", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray() : [];
            if (versions.Length == 0)
            {
                lines.Add($"[state] {id}: no 10.x in {packages}");
            }

            foreach (var version in versions)
            {
                var metadata = Path.Combine(version, ".nupkg.metadata");
                lines.Add($"[state] {id} {Path.GetFileName(version)}: " + (File.Exists(metadata)
                    ? $"complete {File.GetLastWriteTimeUtc(metadata):HH:mm:ss.f} UTC"
                    : $"incomplete ({Directory.EnumerateFileSystemEntries(version).Count()} entries, folder made {Directory.GetCreationTimeUtc(version):HH:mm:ss.f} UTC)"));
            }
        }

        lines.Add($"[state] now {DateTime.UtcNow:HH:mm:ss.f} UTC");
        return string.Join('\n', lines);
    }

    private static bool VbRuntime(SolutionService solutions, string project) =>
        solutions.CompilerInputs.TryGetValue(project, out var inputs) && inputs.Arguments?.Any(a => a.Contains("vbruntime", StringComparison.OrdinalIgnoreCase)) == true;
}
