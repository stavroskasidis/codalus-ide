using Codalus.Projects.Host;
using Codalus.Projects.Protocol;
using Codalus.Rpc;
using Codalus.Workbench.Projects;

namespace Codalus.Projects.Tests;

/// <summary>
/// Item edits (ADR 0033) through the real build host, on a copy of samples/ProjectSystem: the Properties window's Build
/// Action and metadata as the classic IDE writes them under globbing, Include and Exclude, links, moves between projects,
/// Show All Files and item templates.
/// </summary>
public sealed class ItemsIntegrationTests : IAsyncLifetime
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(120);
    private readonly string _root = Path.Combine(Codalus.Platform.RealPath.Resolve(Path.GetTempPath()), "codalus-items-" + Guid.NewGuid().ToString("N"));
    private SolutionService _service = null!;
    private ProjectItemService _items = null!;

    private string Fixture => Path.Combine(_root, "ProjectSystem");

    private string Slnx => Path.Combine(Fixture, "ProjectSystem.slnx");

    private string App => Path.Combine(Fixture, "src", "App", "App.csproj");

    private string AppDir => Path.GetDirectoryName(App)!;

    private string Core => Path.Combine(Fixture, "src", "Core", "Core.csproj");

    private string ItemsProject => Path.Combine(Fixture, "src", "Items", "Items.csproj");

    private static CancellationToken Timeout() =>
        CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken, new CancellationTokenSource(s_timeout).Token).Token;

    public ValueTask InitializeAsync()
    {
        Copy(Path.Combine(BuildHostIntegrationTests.RepoRoot, "samples", "ProjectSystem"), Fixture);
        File.WriteAllText(Path.Combine(_root, "Directory.Build.props"), "<Project />");
        Codalus.Tests.FixtureSdk.Pin(_root);
        File.WriteAllText(Path.Combine(_root, "Directory.Packages.props"), "<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>");
        _service = new SolutionService(() => BuildHostIntegrationTests.HostAssemblyPath, new SupervisionPolicy { InitialBackoff = TimeSpan.FromMilliseconds(50) });
        _service.Log += (_, line) => Console.Error.WriteLine("[host] " + line);
        _items = new ProjectItemService(_service);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _service.DisposeAsync();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void Copy(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (var directory in Directory.EnumerateDirectories(source).Where(d => Path.GetFileName(d) is not ("bin" or "obj")))
        {
            Copy(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    private async Task OpenAsync(string? path = null, int projects = 3)
    {
        await _service.OpenAsync(path ?? Slnx, trusted: true, restore: false, Timeout());
        await WaitUntilAsync(() => _service.Progress is { Completed: true } && _service.Projects.Count == projects);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(started.Elapsed < s_timeout, "Timed out.");
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    private static string Text(string path) => File.ReadAllText(path).ReplaceLineEndings("\n");

    /// <summary>The project file's item groups (from the first ItemGroup on).</summary>
    private static string ItemGroups(string path) => Text(path)[Text(path).IndexOf("  <ItemGroup>", StringComparison.Ordinal)..];

    // ------------------------------------------------------------------ reading

    [Fact]
    public async Task Every_common_build_action_reports_its_item_and_metadata()
    {
        await OpenAsync(ItemsProject, projects: 1);
        var dir = Path.GetDirectoryName(ItemsProject)!;

        var notes = await _items.GetAsync(ItemsProject, Path.Combine(dir, "notes.txt"), Timeout());
        Assert.Equal(("None", true, false), (notes.ItemType, notes.FromGlob, notes.IsLinked));
        var copy = notes.Metadata.Single(m => m.Name == ItemMetadataNames.CopyToOutputDirectory);
        Assert.Equal(("PreserveNewest", "PreserveNewest"), (copy.Value, copy.ProjectValue));
        Assert.Equal([ItemOperations.Update], notes.Elements.Select(e => e.Operation));

        var content = await _items.GetAsync(ItemsProject, Path.Combine(dir, "content.txt"), Timeout());
        Assert.Equal(("Content", false), (content.ItemType, content.FromGlob));
        Assert.Equal(["remove:None", "include:Content"], content.Elements.Select(e => e.Operation + ":" + e.ItemType));

        Assert.Equal("EmbeddedResource", (await _items.GetAsync(ItemsProject, Path.Combine(dir, "data.json"), Timeout())).ItemType);
        Assert.Equal("AdditionalFiles", (await _items.GetAsync(ItemsProject, Path.Combine(dir, "analyzers.json"), Timeout())).ItemType);
        var resx = await _items.GetAsync(ItemsProject, Path.Combine(dir, "Resources.resx"), Timeout());
        Assert.Equal(("EmbeddedResource", "ResXFileCodeGenerator"), (resx.ItemType, resx.Metadata.Single(m => m.Name == ItemMetadataNames.Generator).Value));
        Assert.Contains(resx.Metadata, m => m.Name == "LastGenOutput" && m.Value == "Resources.Designer.cs");
        Assert.Equal("TextTemplatingFileGenerator", (await _items.GetAsync(ItemsProject, Path.Combine(dir, "Greeting.tt"), Timeout())).Metadata.Single(m => m.Name == ItemMetadataNames.Generator).Value);

        var linked = await _items.GetAsync(ItemsProject, Path.Combine(Fixture, "src", "Shared", "Shared.cs"), Timeout());
        Assert.Equal(("Compile", true, @"Linked\Shared.cs"), (linked.ItemType, linked.IsLinked, linked.Link));

        Assert.Equal(["None", "Compile", "Content", "EmbeddedResource", "AdditionalFiles"], content.ItemTypes.Take(5));
    }

    // ------------------------------------------------------------------ Build Action and metadata

    [Fact]
    public async Task Metadata_of_a_globbed_file_is_an_update_item_and_resets_away()
    {
        await OpenAsync();
        var data = Path.Combine(AppDir, "data.txt");
        File.WriteAllText(data, "data");
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == data));

        var result = await _items.SetAsync(App, data, null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = "PreserveNewest" }, Timeout());
        Assert.True(result.Changed);
        Assert.Equal([App], result.UpdatedFiles);
        Assert.Equal("""
              <ItemGroup>
                <!-- A file outside the project folder, shown under Shared\. -->
                <Compile Include="..\Shared\Shared.cs" Link="Shared\Shared.cs" />
                <Compile Remove="Excluded\**" />
                <Compile Remove="ReleaseOnly.cs" Condition="'$(Configuration)' != 'Release'" />
                <None Update="appsettings.json" CopyToOutputDirectory="PreserveNewest" />
                <None Update="data.txt">
                  <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>
                </None>
                <Folder Include="Empty\" />
              </ItemGroup>
            </Project>

            """.ReplaceLineEndings("\n"), ItemGroups(App)[ItemGroups(App).IndexOf("  <ItemGroup>\n    <!--", StringComparison.Ordinal)..]);

        // Unchanged value: no edit. In place: a different value. Reset: the Update item goes.
        Assert.False((await _items.SetAsync(App, data, null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = "PreserveNewest" }, Timeout())).Changed);
        await _items.SetAsync(App, data, null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = "Always" }, Timeout());
        Assert.Contains("<CopyToOutputDirectory>Always</CopyToOutputDirectory>", Text(App), StringComparison.Ordinal);
        await _items.SetAsync(App, data, null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = null }, Timeout());
        Assert.DoesNotContain("data.txt", Text(App), StringComparison.Ordinal);

        // An attribute set in place stays an attribute; the inherited value removes the definition (the minimal change).
        await _items.SetAsync(App, Path.Combine(AppDir, "appsettings.json"), null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = "Always" }, Timeout());
        Assert.Contains("<None Update=\"appsettings.json\" CopyToOutputDirectory=\"Always\" />", Text(App), StringComparison.Ordinal);
        await _items.SetAsync(App, Path.Combine(AppDir, "appsettings.json"), null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = string.Empty }, Timeout());
        Assert.DoesNotContain("appsettings.json", Text(App), StringComparison.Ordinal);
        var info = await _items.GetAsync(App, Path.Combine(AppDir, "appsettings.json"), Timeout());
        Assert.Equal(("None", null), (info.ItemType, info.Metadata.Single(m => m.Name == ItemMetadataNames.CopyToOutputDirectory).ProjectValue));
    }

    [Fact]
    public async Task Changing_the_build_action_of_a_globbed_file_writes_remove_and_include_and_back()
    {
        await OpenAsync();
        var data = Path.Combine(AppDir, "data.txt");
        File.WriteAllText(data, "data");
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == data));
        await _items.SetAsync(App, data, null, new Dictionary<string, string?> { [ItemMetadataNames.CopyToOutputDirectory] = "PreserveNewest" }, Timeout());

        // None → EmbeddedResource: a Remove for the None glob, an Include with the metadata carried over.
        await _items.SetAsync(App, data, "EmbeddedResource", null, Timeout());
        var text = Text(App);
        Assert.Contains("<None Remove=\"data.txt\" />", text, StringComparison.Ordinal);
        Assert.Contains("<EmbeddedResource Include=\"data.txt\">\n      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>\n    </EmbeddedResource>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("None Update=\"data.txt\"", text, StringComparison.Ordinal);
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == data && i.Kind == "EmbeddedResource"));
        Assert.DoesNotContain(_service.Projects[App].Items, i => i.Path == data && i.Kind == "None");

        // Back to None: the glob includes it again, and the metadata becomes an Update item.
        await _items.SetAsync(App, data, "None", null, Timeout());
        text = Text(App);
        Assert.DoesNotContain("Remove=\"data.txt\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("EmbeddedResource Include=\"data.txt\"", text, StringComparison.Ordinal);
        Assert.Contains("<None Update=\"data.txt\">\n      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>\n    </None>", text, StringComparison.Ordinal);

        // A C# file to Content: Compile Remove, Content Include.
        var program = Path.Combine(AppDir, "Program.cs");
        await _items.SetAsync(App, program, "Content", null, Timeout());
        Assert.Contains("<Compile Remove=\"Program.cs\" />", Text(App), StringComparison.Ordinal);
        Assert.Contains("<Content Include=\"Program.cs\" />", Text(App), StringComparison.Ordinal);
        Assert.Equal("Content", (await _items.GetAsync(App, program, Timeout())).ItemType);
    }

    // ------------------------------------------------------------------ include and exclude

    [Fact]
    public async Task Exclude_and_include_write_and_remove_remove_items()
    {
        await OpenAsync();
        var original = Text(App);
        var program = Path.Combine(AppDir, "Program.cs");

        await _items.ExcludeAsync(App, [program], Timeout());
        Assert.Contains("<Compile Remove=\"ReleaseOnly.cs\" Condition=\"'$(Configuration)' != 'Release'\" />\n    <Compile Remove=\"Program.cs\" />", Text(App), StringComparison.Ordinal);
        // The project's new items have been reported when the edit returns, not a watcher's debounce later (the
        // Solution Explorer kept an excluded folder, selected and "in the project", until then: the command sweep).
        Assert.DoesNotContain(_service.Projects[App].Items, i => i.Path == program);
        await _items.IncludeAsync(App, [program], Timeout());
        Assert.Equal(original, Text(App));
        Assert.Contains(_service.Projects[App].Items, i => i.Path == program);

        // A file under a wildcard Remove: an explicit Include.
        var ignored = Path.Combine(AppDir, "Excluded", "Ignored.cs");
        await _items.IncludeAsync(App, [ignored], Timeout());
        Assert.Contains("<Compile Include=\"Excluded\\Ignored.cs\" />", Text(App), StringComparison.Ordinal);
        Assert.Equal("Compile", (await _items.GetAsync(App, ignored, Timeout())).ItemType);
        await _items.ExcludeAsync(App, [ignored], Timeout());
        Assert.Equal(original, Text(App));

        // A folder: Remove items for each default glob, as the classic IDE writes them; Include takes them away.
        var forms = Path.Combine(AppDir, "Forms");
        await _items.ExcludeAsync(App, [forms], Timeout());
        foreach (var type in new[] { "Compile", "EmbeddedResource", "None" })
        {
            Assert.Contains($"<{type} Remove=\"Forms\\**\" />", Text(App), StringComparison.Ordinal);
        }

        Assert.DoesNotContain(_service.Projects[App].Items, i => i.Path.StartsWith(forms, StringComparison.OrdinalIgnoreCase));
        await _items.IncludeAsync(App, [forms], Timeout());
        Assert.Equal(original, Text(App));
        Assert.Contains(_service.Projects[App].Items, i => i.Path.StartsWith(forms, StringComparison.OrdinalIgnoreCase));

        // A linked file: excluding it removes the link.
        var shared = Path.Combine(Fixture, "src", "Shared", "Shared.cs");
        await _items.ExcludeAsync(App, [shared], Timeout());
        Assert.DoesNotContain("Shared.cs", Text(App), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edits_one_after_another_never_reload_a_project_while_a_build_reads_it()
    {
        // Windows CI (develop run 39505256369): an edit reloaded the project's XML while the previous edit's design-time
        // build read it from the same cache, and the edit failed with a NullReferenceException in XmlNode.RemoveChild.
        await OpenAsync();
        var program = Path.Combine(AppDir, "Program.cs");
        var original = Text(App);
        for (var i = 0; i < 20; i++)
        {
            await _items.ExcludeAsync(App, [program], Timeout());
            await _items.IncludeAsync(App, [program], Timeout());
        }

        Assert.Equal(original, Text(App));
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(item => item.Path == program));
    }

    [Fact]
    public async Task Add_existing_item_copies_or_links()
    {
        await OpenAsync();
        var outside = Path.Combine(Fixture, "src", "Shared", "Extra.cs");
        File.WriteAllText(outside, "namespace Shared;\n\ninternal static class Extra;\n");

        var linked = await _items.AddExistingAsync(App, Path.Combine(AppDir, "Shared"), [outside], asLink: true, Timeout());
        Assert.Empty(linked.CreatedPaths);
        Assert.Contains("<Compile Include=\"..\\Shared\\Extra.cs\" Link=\"Shared\\Extra.cs\" />", Text(App), StringComparison.Ordinal);
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == outside && i.Link == @"Shared\Extra.cs"));
        var again = await _items.AddExistingAsync(App, AppDir, [outside], asLink: true, Timeout()); // already linked
        Assert.Empty(again.UpdatedFiles);

        var before = Text(App);
        var copied = await _items.AddExistingAsync(App, Path.Combine(AppDir, "Forms"), [outside], asLink: false, Timeout());
        Assert.Equal([Path.Combine(AppDir, "Forms", "Extra.cs")], copied.CreatedPaths);
        Assert.True(File.Exists(copied.CreatedPaths[0]));
        Assert.Equal(before, Text(App)); // the glob includes the copy
        await Assert.ThrowsAsync<JsonRpcRemoteException>(() => _items.AddExistingAsync(App, Path.Combine(AppDir, "Forms"), [outside], asLink: false, Timeout()));
    }

    [Fact]
    public async Task A_new_folder_is_a_folder_item_until_a_file_fills_it()
    {
        // #614: an empty folder that isn't an item shows only with Show All Files, so New Folder writes a Folder item,
        // as the classic IDE does, and the first file in it takes the item away.
        await OpenAsync();
        var original = Text(App);
        var models = Path.Combine(AppDir, "Models");
        static bool IsFolderItem(ProjectItemInfo item, string path) =>
            item.Kind == "Folder" && Path.TrimEndingDirectorySeparator(item.Path) == path;

        var created = await _service.CreateFolderAsync(models, Timeout());
        Assert.Equal([App], created.UpdatedFiles);
        Assert.Contains("<Folder Include=\"Empty\\\" />\n    <Folder Include=\"Models\\\" />", Text(App), StringComparison.Ordinal);
        Assert.Contains(_service.Projects[App].Items, i => IsFolderItem(i, models));

        // A folder in a new folder: its own item; the outer folder's stays until a file is in it.
        var entities = Path.Combine(models, "Entities");
        await _service.CreateFolderAsync(entities, Timeout());
        Assert.Contains("<Folder Include=\"Models\\Entities\\\" />", Text(App), StringComparison.Ordinal);

        var order = Path.Combine(entities, "Order.cs");
        var file = await _service.CreateFileAsync(order, "namespace App.Models;\n", Timeout());
        Assert.Equal([App], file.UpdatedFiles);
        Assert.Equal(original, Text(App));
        Assert.DoesNotContain(_service.Projects[App].Items, i => IsFolderItem(i, models) || IsFolderItem(i, entities));
        Assert.Contains(_service.Projects[App].Items, i => i.Path == order);

        // A file where no Folder item is left: the project file stays as it is.
        Assert.Empty((await _service.CreateFileAsync(Path.Combine(models, "Customer.cs"), "namespace App.Models;\n", Timeout())).UpdatedFiles);
        Assert.Equal(original, Text(App));
    }

    [Fact]
    public async Task Moves_and_copies_into_a_new_folder_take_its_folder_item_away()
    {
        // #614, as the classic IDE does: what is moved or copied into an empty folder of the project shows that folder,
        // so its Folder item goes; an empty folder moved or copied in gets one, as New Folder's.
        await OpenAsync();
        var original = Text(App);
        var models = Path.Combine(AppDir, "Models");

        // A file moved in, then copied in again.
        await _service.CreateFolderAsync(models, Timeout());
        var data = Path.Combine(AppDir, "data.txt");
        File.WriteAllText(data, "data");
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == data));
        var moved = await _service.MoveAsync([data], models, copy: false, Timeout());
        Assert.Contains(App, moved.UpdatedFiles);
        Assert.Equal(original, Text(App));
        Assert.Contains(_service.Projects[App].Items, i => i.Path == Path.Combine(models, "data.txt"));

        var copies = Path.Combine(AppDir, "Copies");
        await _service.CreateFolderAsync(copies, Timeout());
        await _service.MoveAsync([Path.Combine(models, "data.txt")], copies, copy: true, Timeout());
        Assert.Equal(original, Text(App));

        // A folder holding a file, moved in.
        var reports = Path.Combine(AppDir, "Reports");
        await _service.CreateFolderAsync(reports, Timeout());
        await _service.CreateFileAsync(Path.Combine(reports, "Report.cs"), "namespace App;\n", Timeout());
        Assert.Equal(original, Text(App));
        var archive = Path.Combine(AppDir, "Archive");
        await _service.CreateFolderAsync(archive, Timeout());
        Assert.Contains("<Folder Include=\"Archive\\\" />", Text(App), StringComparison.Ordinal);
        await _service.MoveAsync([reports], archive, copy: false, Timeout());
        Assert.Equal(original, Text(App));
        Assert.Contains(_service.Projects[App].Items, i => i.Path == Path.Combine(archive, "Reports", "Report.cs"));

        // An empty folder copied in gets a Folder item where it was put.
        var drafts = Path.Combine(Fixture, "src", "Drafts");
        Directory.CreateDirectory(drafts);
        await _service.MoveAsync([drafts], Path.Combine(AppDir, "Forms"), copy: true, Timeout());
        Assert.Contains("<Folder Include=\"Forms\\Drafts\\\" />", Text(App), StringComparison.Ordinal);

        // A file moved into another project's new folder.
        var contracts = Path.Combine(Path.GetDirectoryName(Core)!, "Contracts");
        await _service.CreateFolderAsync(contracts, Timeout());
        Assert.Contains("<Folder Include=\"Contracts\\\" />", Text(Core), StringComparison.Ordinal);
        await _service.MoveAsync([Path.Combine(archive, "Reports", "Report.cs")], contracts, copy: false, Timeout());
        Assert.DoesNotContain("<Folder", Text(Core), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_operation_returns_once_the_projects_it_evaluated_are_in()
    {
        // The host sends a project it evaluated again before the file operation's result, but the result completed the
        // call as soon as it was read, ahead of the notifications still waiting for their handlers: a new file's project
        // still had the Folder item it took away (Linux CI, PR 617's run 46414794655). Here a slow handler of the
        // evaluation's progress holds the notifications behind it.
        await OpenAsync();
        var models = Path.Combine(AppDir, "Models");
        var slow = 0;
        _service.ProgressChanged += (_, progress) =>
        {
            if (!progress.Completed && Volatile.Read(ref slow) == 1)
            {
                Thread.Sleep(500);
            }
        };

        Volatile.Write(ref slow, 1);
        await _service.CreateFolderAsync(models, Timeout());
        Assert.Contains(_service.Projects[App].Items, i => i.Kind == "Folder" && Path.TrimEndingDirectorySeparator(i.Path) == models);

        var order = Path.Combine(models, "Order.cs");
        await _service.CreateFileAsync(order, "namespace App.Models;\n", Timeout());
        Assert.Contains(_service.Projects[App].Items, i => i.Path == order);
        Assert.DoesNotContain(_service.Projects[App].Items, i => i.Kind == "Folder" && Path.TrimEndingDirectorySeparator(i.Path) == models);
    }

    // ------------------------------------------------------------------ moves between projects

    [Fact]
    public async Task Moving_a_file_into_another_project_carries_its_items()
    {
        await OpenAsync();
        var appsettings = Path.Combine(AppDir, "appsettings.json");
        var coreDir = Path.GetDirectoryName(Core)!;

        // An Update item (CopyToOutputDirectory) moves to the target project.
        await _service.MoveAsync([appsettings], coreDir, copy: false, Timeout());
        Assert.DoesNotContain("appsettings.json\"", Text(App), StringComparison.Ordinal);
        Assert.Contains("<None Update=\"appsettings.json\">\n      <CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>\n    </None>", Text(Core), StringComparison.Ordinal);

        // A non-default Build Action: Remove + Include in the target; a copy leaves the source as it was.
        var data = Path.Combine(AppDir, "data.txt");
        File.WriteAllText(data, "data");
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == data));
        await _items.SetAsync(App, data, "EmbeddedResource", null, Timeout());
        var app = Text(App);
        await _service.MoveAsync([data], coreDir, copy: true, Timeout());
        Assert.Equal(app, Text(App));
        Assert.Contains("<None Remove=\"data.txt\" />", Text(Core), StringComparison.Ordinal);
        Assert.Contains("<EmbeddedResource Include=\"data.txt\" />", Text(Core), StringComparison.Ordinal);
        await WaitUntilAsync(() => _service.Projects[Core].Items.Any(i => i.Path == Path.Combine(coreDir, "data.txt") && i.Kind == "EmbeddedResource"));
    }

    [Fact]
    public async Task A_copy_into_its_own_folder_gets_a_name_of_its_own_and_its_items()
    {
        // #682: as in the classic IDE and the file manager, "data - Copy.txt", then "data - Copy (2).txt"; the copy keeps
        // the original's Build Action, and the original stays as it was.
        await OpenAsync();
        var data = Path.Combine(AppDir, "data.txt");
        File.WriteAllText(data, "data");
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == data));
        await _items.SetAsync(App, data, "EmbeddedResource", null, Timeout());

        var first = await _service.MoveAsync([data], AppDir, copy: true, Timeout());
        var copy = Path.Combine(AppDir, "data - Copy.txt");
        Assert.Equal([copy], first.CreatedPaths);
        Assert.Equal("data", File.ReadAllText(copy));
        Assert.Contains("<EmbeddedResource Include=\"data.txt\" />", Text(App), StringComparison.Ordinal);
        Assert.Contains("<EmbeddedResource Include=\"data - Copy.txt\" />", Text(App), StringComparison.Ordinal);
        await WaitUntilAsync(() => _service.Projects[App].Items.Any(i => i.Path == copy && i.Kind == "EmbeddedResource"));

        var second = await _service.MoveAsync([data + Path.DirectorySeparatorChar], AppDir + Path.DirectorySeparatorChar, copy: true, Timeout());
        Assert.Equal([Path.Combine(AppDir, "data - Copy (2).txt")], second.CreatedPaths);

        // A folder: "Models - Copy", with what's in it.
        var models = Path.Combine(AppDir, "Models");
        await _service.CreateFolderAsync(models, Timeout());
        await _service.CreateFileAsync(Path.Combine(models, "Order.cs"), "namespace App.Models;\n", Timeout());
        var folder = await _service.MoveAsync([models], AppDir, copy: true, Timeout());
        Assert.Equal([Path.Combine(AppDir, "Models - Copy")], folder.CreatedPaths);
        Assert.True(File.Exists(Path.Combine(AppDir, "Models - Copy", "Order.cs")));

        // Into another folder, a name that's taken is still an error, not a renamed copy.
        await Assert.ThrowsAsync<JsonRpcRemoteException>(() => _service.MoveAsync([Path.Combine(models, "Order.cs")], Path.Combine(AppDir, "Models - Copy"), copy: true, Timeout()));
    }

    [Theory]
    [InlineData("Order.cs", false, "Order - Copy.cs")]
    [InlineData("Form1.Designer.cs", false, "Form1.Designer - Copy.cs")]
    [InlineData(".editorconfig", false, ".editorconfig - Copy")]
    [InlineData("LICENSE", false, "LICENSE - Copy")]
    [InlineData("v1.2", true, "v1.2 - Copy")]
    public void A_copy_is_named_as_the_classic_IDE_names_it(string name, bool folder, string expected)
    {
        var directory = Directory.CreateTempSubdirectory("codalus-copyname-").FullName;
        try
        {
            var source = Path.Combine(directory, name);
            if (folder)
            {
                Directory.CreateDirectory(source);
            }
            else
            {
                File.WriteAllText(source, string.Empty);
            }

            Assert.Equal(Path.Combine(directory, expected), CopyNames.Destination(source));
            Directory.CreateDirectory(Path.Combine(directory, expected));
            Assert.Equal(Path.Combine(directory, expected.Replace(" - Copy", " - Copy (2)", StringComparison.Ordinal)), CopyNames.Destination(source));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // ------------------------------------------------------------------ Show All Files

    [Fact]
    public async Task The_tree_lists_files_that_are_not_items()
    {
        await OpenAsync();
        var tree = await _items.ListTreeAsync(AppDir, Timeout());
        Assert.False(tree.Truncated);
        Assert.Contains(tree.Entries, e => e.Path == Path.Combine(AppDir, "Excluded", "Ignored.cs") && !e.IsDirectory);
        Assert.Contains(tree.Entries, e => e.Path == Path.Combine(AppDir, "Excluded") && e.IsDirectory);
        Assert.DoesNotContain(_service.Projects[App].Items, i => i.Path == Path.Combine(AppDir, "Excluded", "Ignored.cs"));

        var limited = await _items.ListTreeAsync(Fixture, Timeout(), maxEntries: 3);
        Assert.True(limited.Truncated);
        Assert.Equal(3, limited.Entries.Length);

        var changed = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        _service.FilesChanged += (_, changes) => changed.TrySetResult(changes.Directories);
        File.WriteAllText(Path.Combine(AppDir, "Excluded", "New.txt"), "new");
        Assert.Contains(Path.Combine(AppDir, "Excluded"), await changed.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken));
    }

    // ------------------------------------------------------------------ folder mode

    [Fact]
    public async Task A_folder_opens_without_projects_then_loads_builds_and_remembers_them()
    {
        var folder = Path.Combine(Fixture, "FolderOnly");
        var solution = await _service.OpenAsync(folder, trusted: true, restore: false, Timeout());
        Assert.Equal((SolutionFormats.Folder, folder, "FolderOnly"), (solution.Format, solution.Path, solution.Name));
        Assert.Equal(folder, solution.Directory);
        Assert.Empty(solution.Projects);

        var discovered = await _items.DiscoverProjectsAsync(Timeout());
        var tool = Path.Combine(folder, "src", "Tool", "Tool.csproj");
        var lib = Path.Combine(folder, "src", "Lib", "Lib.csproj");
        Assert.Equal([lib, tool], discovered);

        await _items.SetFolderProjectsAsync(discovered, Timeout());
        await WaitUntilAsync(() => _service.Solution!.Projects.Length == 2 && _service.Projects.Count == 2 && _service.Projects.Values.All(p => p.State == ProjectStates.Loaded));
        Assert.Contains("src/Tool/Tool.csproj", File.ReadAllText(Path.Combine(folder, ".codalus", "folder.json")), StringComparison.Ordinal);

        // A build of both, through a generated solution.
        var output = new System.Collections.Concurrent.ConcurrentQueue<string>();
        _service.BuildOutput += (_, line) => output.Enqueue(line);
        var build = await _service.BuildAsync(BuildTargets.Build, null, BuildLimit.Token());
        Assert.True(build.Succeeded, string.Join("\n", output.TakeLast(40)));
        Assert.True(File.Exists(Path.Combine(folder, ".codalus", "state", "folder", "folder.slnx"))); // where Git doesn't show it
        Assert.False(File.Exists(Path.Combine(folder, ".codalus", "folder.slnx")));
        Assert.True(Directory.Exists(Path.Combine(folder, "src", "Tool", "bin")));

        // Reopened: the projects are loaded again; removing one keeps the other.
        solution = await _service.OpenAsync(folder, trusted: true, restore: false, Timeout());
        Assert.Equal(2, solution.Projects.Length);
        await _service.RemoveProjectAsync(lib, Timeout());
        await WaitUntilAsync(() => _service.Solution!.Projects.Length == 1);
        Assert.DoesNotContain("Lib.csproj", File.ReadAllText(Path.Combine(folder, ".codalus", "folder.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_untrusted_folder_lists_its_files_but_evaluates_nothing()
    {
        var folder = Path.Combine(Fixture, "FolderOnly");
        Directory.CreateDirectory(Path.Combine(folder, ".codalus"));
        File.WriteAllText(Path.Combine(folder, ".codalus", "folder.json"), "{ \"projects\": [\"src/Tool/Tool.csproj\"] }");
        var solution = await _service.OpenAsync(folder, trusted: false, restore: false, Timeout());
        Assert.Single(solution.Projects);
        var tree = await _items.ListTreeAsync(folder, Timeout());
        Assert.Contains(tree.Entries, e => e.Path == Path.Combine(folder, "scripts", "notes.txt"));
        Assert.Equal(2, (await _items.DiscoverProjectsAsync(Timeout())).Count);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Empty(_service.Projects);
        await Assert.ThrowsAsync<JsonRpcRemoteException>(() => _items.GetAsync(Path.Combine(folder, "src", "Tool", "Tool.csproj"), Path.Combine(folder, "src", "Tool", "Program.cs"), Timeout()));
    }

    // ------------------------------------------------------------------ item templates

    [Fact]
    public async Task A_dotnet_new_item_template_runs_in_the_project_folder()
    {
        var hive = Path.Combine(_root, "hive");
        Environment.SetEnvironmentVariable("CODALUS_TEMPLATE_HIVE", hive);
        await OpenAsync();
        var forms = Path.Combine(AppDir, "Forms");
        var result = await _items.InstantiateAsync(new InstantiateTemplateParams("class", "Invoice", forms, App), Timeout());
        Assert.Equal([Path.Combine(forms, "Invoice.cs")], result.CreatedPaths);
        Assert.Contains("class Invoice", File.ReadAllText(result.CreatedPaths[0]), StringComparison.Ordinal);

        var failure = await Assert.ThrowsAsync<JsonRpcRemoteException>(() => _items.InstantiateAsync(new InstantiateTemplateParams("no-such-template-xyz", "X", forms, App), Timeout()));
        Assert.Contains("no-such-template-xyz", failure.Message, StringComparison.Ordinal);
    }
}
