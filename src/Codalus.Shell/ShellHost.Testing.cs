using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using MenuItem = Avalonia.Controls.MenuItem;
using Codalus.LanguageServices.Protocol;
using Codalus.Shell.Controls;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Menus;
using Codalus.Workbench.Plugins;
using Codalus.Workbench.StatusBar;
using Codalus.Workbench.Testing;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Testing (ADR 0010): the Test Explorer's model fed by test controllers (the .NET test plugin), runs from the explorer,
/// the editor and the Test menu, playlists and TRX files.
/// </summary>
public sealed partial class ShellHost
{
    public const string TestHistorySetting = "testing.historyLength";
    public const string ShowExplorerOnRunSetting = "testing.showExplorerOnRun";

    private const string TestStatusItem = "codalus.tests";
    private WorkbenchProposedApi? _proposedApi;
    private bool _testsActivated;
    private string? _lastFailureKey;

    public TestService Tests { get; private set; } = null!;

    public TestExplorerViewModel TestExplorer { get; private set; } = null!;

    public CoverageResultsViewModel CoverageResults { get; private set; } = null!;

    TestService IEditorServices.Tests => Tests;

    private void InitializeTesting()
    {
        Tests = new TestService { HistoryLength = Workbench.Settings.GetInt32(TestHistorySetting, 10) };
        _proposedApi = new WorkbenchProposedApi(Solutions, Builds, Debugger, Languages, _ => Ui.RunAsync(SaveBeforeTestBuildAsync))
        {
            Terminals = Terminals,
            DefaultTerminalDirectory = TerminalDirectory,
            ShowTerminal = session => Ui.Post(() =>
            {
                Layout.ShowToolWindow(TerminalViewModel.ToolWindowId);
                TerminalWindow.Show(session);
            }),
        };
        Plugins.ProposedApi = _proposedApi;
        Plugins.TestSink = Tests;
        TestExplorer = new TestExplorerViewModel(this);
        CoverageResults = new CoverageResultsViewModel(this);
        Tests.CoverageReported += (_, _) => Ui.Post(() => Layout.ShowToolWindow(CoverageResultsViewModel.ToolWindowId, focus: false));
        Tests.Coverage.Changed += (_, _) => Ui.Post(() => Workbench.Context.Set("coverageAvailable", Tests.Coverage.HasCoverage));
        Solutions.ProjectChanged += (_, project) =>
        {
            if (project.IsTestProject)
            {
                Ui.Post(ActivateTestProviders);
            }
        };
        Solutions.SolutionChanged += (_, _) => Ui.Post(OnTestSolutionChanged);
        Tests.RunningChanged += (_, _) => Ui.Post(UpdateTestStatus);
        if (Diagnostics.BenchEvents.BenchEvents.Enabled)
        {
            Tests.Changed += (_, _) => Diagnostics.BenchEvents.BenchEvents.Emit(
                Diagnostics.BenchEvents.BenchEventNames.TestTree,
                [("tests", Tests.Read(roots => roots.Sum(r => r.Leaves().Count()))), ("controllers", Tests.Controllers.Count)]);
        }
        Tests.RunFinished += (_, run) => Ui.Post(() => OnTestRunFinished(run));

        // The runs' output goes to Output > Tests as it comes, from the controller's thread (the channel is thread-safe and
        // capped): read whole at a run's end, on the UI thread, a verbose run froze the window (M56).
        Tests.RunBegan += (_, run) =>
        {
            if (run.StartedAlone)
            {
                TestsChannel.Clear();
            }
        };
        Tests.RunOutput += (_, output) => TestsChannel.Append(output.Text);
        Workbench.Settings.Changed += (_, e) =>
        {
            if (e.Affects(TestHistorySetting))
            {
                Tests.HistoryLength = Workbench.Settings.GetInt32(TestHistorySetting, 10);
            }
        };
    }

    /// <summary>The Test Explorer's content; opening it starts the test providers (<c>onView:testExplorer</c>).</summary>
    private TestExplorerViewModel OpenTestExplorer()
    {
        _ = Plugins.OnViewOpenedAsync(TestExplorerViewModel.ToolWindowId, CancellationToken.None);
        return TestExplorer;
    }

    private async Task SaveBeforeTestBuildAsync()
    {
        if (Workbench.Settings.GetBoolean(SaveAllBeforeBuildSetting, true))
        {
            await SaveAllAsync().ConfigureAwait(true);
        }
    }

    /// <summary>The first test project of a solution starts the test providers (activation event <c>onTestProjects</c>).</summary>
    private void ActivateTestProviders()
    {
        if (_testsActivated)
        {
            return;
        }

        _testsActivated = true;
        Diagnostics.BenchEvents.BenchEvents.Emit("test_providers");
        _ = Plugins.ActivateByEventAsync("onTestProjects", CancellationToken.None);
    }

    private void OnTestSolutionChanged()
    {
        if (Solutions.Solution is not { } solution)
        {
            _testsActivated = false;
            TestExplorer.SetPlaylists([]);
            TestExplorer.SetEnvironments([]);
            return;
        }

        TestExplorer.SetPlaylists(Playlists.Load(PlaylistAnchor(solution)));
        LoadTestEnvironments();
        if (Solutions.Projects.Values.Any(p => p.IsTestProject))
        {
            ActivateTestProviders();
        }
    }

    private void UpdateTestStatus()
    {
        Workbench.Context.Set("testsRunning", Tests.IsRunning);
        if (Tests.IsRunning)
        {
            Workbench.StatusBar.Set(new StatusBarItem(TestStatusItem, Localizer.Get("msg.testing.runningTests", "Running tests…"), StatusBarAlignment.Left, 40, "shell")
            {
                Tooltip = Localizer.Get("msg.testing.cancelTheTestRun", "Cancel the test run"),
                Command = "testing.cancel",
            });
        }
    }

    private void OnTestRunFinished(TestRunRecord run)
    {
        var passed = run.Count(TestOutcome.Passed);
        var failed = run.Count(TestOutcome.Failed) + run.Count(TestOutcome.Errored);
        var skipped = run.Count(TestOutcome.Skipped);
        var text = Localizer.Format("msg.testing.testsPassedFailedSkipped", "Tests: {0} passed, {1} failed, {2} skipped", passed, failed, skipped);
        Workbench.StatusBar.Set(new StatusBarItem(TestStatusItem, failed > 0 ? $"✗ {text}" : $"✓ {text}", StatusBarAlignment.Left, 40, "shell")
        {
            Tooltip = Localizer.Format("msg.testing.runFinishedClickToOpen", "{0} finished. Click to open the Test Explorer.", run.Name),
            Command = BuiltIns.ViewCommandPrefix + TestExplorerViewModel.ToolWindowId,
        });
        // The run's output is in the channel already (RunOutput); then the files the run produced (coverage reports, logs):
        // where to find them.
        foreach (var attachment in run.Attachments)
        {
            var where = DocumentUris.ToPath(attachment.Uri) ?? attachment.Uri;
            TestsChannel.Append($"Attachment: {attachment.DisplayName ?? Path.GetFileName(where)}: {where}\n");
        }
    }

    /// <summary>Output &gt; Tests: what test runs write.</summary>
    private Codalus.Workbench.Output.OutputChannel TestsChannel => Workbench.Output.GetOrCreate("codalus.tests", "Tests");

    /// <summary>
    /// A test's whole result as text (<see cref="TestExplorerViewModel.DetailsText"/>) in a read-only editor tab, which
    /// shows only the lines in view: the Test Explorer's details pane shows part of a long one (M56).
    /// </summary>
    public CodeEditorDocument OpenTestDetails(string test, string text)
    {
        var uri = "codalus-test-result:///" + Uri.EscapeDataString(test);
        if (Editors.FirstOrDefault(e => e.Model.Uri == uri) is { } open)
        {
            Layout.CloseDocument(open);
        }

        var name = string.Concat(test.Select(c => char.IsLetterOrDigit(c) || c is '_' or '.' ? c : '_')).Trim('_', '.');
        var model = CodeDocument.ReadOnly(Path.Combine("Test results", (name.Length == 0 ? "test" : name) + ".txt"), uri, text, Localizer.Get("msg.testing.testResult", "test result"));
        var view = CreateView(model, primary: true);
        Layout.OpenDocument(view, focus: true);
        return view;
    }

    // ------------------------------------------------------------------ running

    /// <summary>
    /// Runs tests (<paramref name="keys"/> null: all) with the providers' default profile of <paramref name="kind"/>.
    /// Starts the providers if needed; reports problems in the status bar instead of throwing.
    /// </summary>
    public async Task RunTestsAsync(TestRunKind kind, IReadOnlyList<string>? keys)
    {
        if (Solutions.Solution is not { } solution)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.openASolutionToRunIts", "Open a solution to run its tests."), TimeSpan.FromSeconds(4));
            return;
        }

        if (!solution.Trusted)
        {
            Workbench.Notifications.Warning(Localizer.Get("msg.testing.testsRunOnlyInTrustedFolders", "Tests run only in trusted folders."));
            return;
        }

        if (Tests.IsRunning)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.testsAreAlreadyRunning", "Tests are already running."), TimeSpan.FromSeconds(4));
            return;
        }

        if (TestExplorer.Environment is { } environment)
        {
            await RunTestsInEnvironmentAsync(environment, kind, keys).ConfigureAwait(true);
            return;
        }

        ActivateTestProviders();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (Tests.DefaultProfiles(kind).Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(100).ConfigureAwait(true);
        }

        if (Workbench.Settings.GetBoolean(ShowExplorerOnRunSetting, true))
        {
            Layout.ShowToolWindow(TestExplorerViewModel.ToolWindowId, focus: false);
        }

        if (!await Tests.RunAsync(kind, keys).ConfigureAwait(true))
        {
            var message = keys is { Count: 0 } ? Localizer.Get("msg.testing.noTestsToRun", "There are no tests to run.")
                : kind switch
                {
                    TestRunKind.Debug => Localizer.Get("msg.testing.noProviderCanDebug", "No test provider can debug these tests."),
                    TestRunKind.Coverage => Localizer.Get("msg.testing.noProviderCanCollectCoverage", "No test provider can collect coverage for these tests."),
                    _ => Localizer.Get("msg.testing.noProviderCanRun", "No test provider can run these tests."),
                };
            StatusBar.ShowMessage(message, TimeSpan.FromSeconds(5));
        }
    }

    /// <summary>The test item at the active editor's caret (the innermost test or class around it).</summary>
    private TestNode? TestAtCursor()
    {
        if (ActiveEditor is not { Controller: { } controller } editor)
        {
            return null;
        }

        var line = controller.Editor.TextArea.Caret.Line - 1;
        return Tests.FindAt(DocumentUris.FromPath(editor.Model.Path), line);
    }

    public Task RunTestsAtCursorAsync(TestRunKind kind)
    {
        if (TestAtCursor() is not { } node)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.thereIsNoTestAtThe", "There is no test at the cursor."), TimeSpan.FromSeconds(4));
            return Task.CompletedTask;
        }

        return RunTestsAsync(kind, [node.Key]);
    }

    public Task ShowTestAtCursorInExplorer()
    {
        if (TestAtCursor() is { } node)
        {
            ShowInTestExplorer(node);
        }

        return Task.CompletedTask;
    }

    private void ShowInTestExplorer(TestNode node)
    {
        Layout.ShowToolWindow(TestExplorerViewModel.ToolWindowId);
        TestExplorer.Grouping = TestGrouping.Hierarchy;
        TestExplorer.Reveal(node.Key);
    }

    public async Task RefreshTestsAsync()
    {
        ActivateTestProviders();
        await Tests.RefreshAsync().ConfigureAwait(true);
    }

    /// <summary>Opens the next (or previous) failed test's failure location, and selects it in the Test Explorer.</summary>
    public async Task GoToFailedTestAsync(bool forward)
    {
        var failed = Tests.Read(roots => roots.SelectMany(r => r.Leaves()).Where(l => l.Outcome.IsFailure()).ToList());
        if (failed.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.noFailedTests", "No failed tests."), TimeSpan.FromSeconds(3));
            return;
        }

        var index = failed.FindIndex(f => f.Key == _lastFailureKey);
        index = index < 0 ? (forward ? 0 : failed.Count - 1) : (index + (forward ? 1 : -1) + failed.Count) % failed.Count;
        var test = failed[index];
        _lastFailureKey = test.Key;
        ShowInTestExplorer(test);

        // The failing frame in the solution's own code, else the test's declaration.
        var frames = StackTraces.Parse(test.Result is { Messages.Count: > 0 } failure ? failure.Messages[0].StackTrace : null);
        var root = Solutions.Solution?.Directory;
        if (StackTraces.FirstUserFrame(frames, f => root is not null && f.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(f)) is { File: { } file } frame && File.Exists(file))
        {
            await OpenFileAsync(file, preview: false, new Position(Math.Max(0, frame.Line - 1), 0)).ConfigureAwait(true);
        }
        else if ((test.Uri ?? test.Parent?.Uri) is { } uri && DocumentUris.ToPath(uri) is { } path)
        {
            await OpenFileAsync(path, preview: false, new Position(test.Range?.StartLine ?? test.Parent?.Range?.StartLine ?? 0, 0)).ConfigureAwait(true);
        }
    }

    // ------------------------------------------------------------------ editor

    void IEditorServices.ShowTestMenu(TestNode test, Control anchor)
    {
        var key = test.Key;
        var menu = new ContextMenu();
        MenuItem Item(string header, string icon, Action action, bool whileRunning = false)
        {
            var item = Controls.MenuEntry.Create(header, icon, click: action);
            item.IsEnabled = !Tests.IsRunning || whileRunning;
            return item;
        }

        menu.Items.Add(Item(Localizer.Get("msg.testing.run", "Run"), "play", () => _ = RunTestsAsync(TestRunKind.Run, [key])));
        menu.Items.Add(Item(Localizer.Get("msg.testing.debug", "Debug"), "debug", () => _ = RunTestsAsync(TestRunKind.Debug, [key])));
        menu.Items.Add(Item(Localizer.Get("msg.testing.runWithCoverage", "Run with Coverage"), "coverage", () => _ = RunTestsAsync(TestRunKind.Coverage, [key])));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Localizer.Get("msg.testing.showInTestExplorer", "Show in Test Explorer"), "beaker", () =>
        {
            if (Tests.Find(key) is { } node)
            {
                ShowInTestExplorer(node);
            }
        }, whileRunning: true));
        menu.Open(anchor);
    }

    void IEditorServices.RunCommand(string commandId) => Run(commandId);

    void IEditorServices.ShowEditorContextMenu(CodeEditorController editor, Control anchor) => EditorContextMenu(editor)?.Open(anchor);

    /// <summary>The editor's context menu for a document and its caret (ADR 0010: <c>editor/context</c>), or null when nothing is registered there.</summary>
    internal ContextMenu? EditorContextMenu(CodeEditorController editor)
    {
        var caret = editor.Editor.TextArea.Caret;
        JsonElement[] args =
        [
            JsonSerializer.SerializeToElement(DocumentUris.FromPath(editor.Model.Path), Docking.ShellJsonContext.Default.String),
            JsonSerializer.SerializeToElement(caret.Line - 1, Docking.ShellJsonContext.Default.Int32),
            JsonSerializer.SerializeToElement(caret.Column - 1, Docking.ShellJsonContext.Default.Int32),
        ];
        return Views.MenuBuilder.Context(this, MenuLocations.EditorContext, command => CommandFor(command, args));
    }

    // ------------------------------------------------------------------ playlists

    public async Task AddToPlaylistAsync(IReadOnlyList<string> keys)
    {
        if (Solutions.Solution is not { } solution)
        {
            return;
        }

        if (keys.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.selectTestsInTheTestExplorer", "Select tests in the Test Explorer first."), TimeSpan.FromSeconds(4));
            return;
        }

        var existing = Playlists.Load(PlaylistAnchor(solution));
        var choices = existing.Select(p => new QuickPickItem(p.Name) { Detail = Localizer.Format("msg.testing.playlistItems", "{0} items", p.Tests.Count), Tag = p })
            .Prepend(new QuickPickItem(Localizer.Get("msg.testing.newPlaylistEllipsis", "New Playlist…"))).ToList();
        var picked = existing.Count == 0 ? choices[0] : await Palette.ShowAsync(choices, Localizer.Get("msg.testing.addToPlaylist", "Add to playlist")).ConfigureAwait(true);
        if (picked is null)
        {
            return;
        }

        Playlist playlist;
        if (picked.Tag is Playlist chosen)
        {
            playlist = chosen with { Tests = [.. chosen.Tests.Union(keys, StringComparer.Ordinal)] };
        }
        else
        {
            var name = await Dialogs.InputAsync(Localizer.Get("msg.testing.newPlaylist", "New Playlist"), Localizer.Get("msg.testing.nameOfThePlaylist", "Name of the playlist:"), Localizer.Format("msg.testing.defaultPlaylistName", "Playlist {0}", (existing.Count + 1).ToString(CultureInfo.CurrentCulture))).ConfigureAwait(true);
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            playlist = new Playlist(name.Trim(), [.. keys]);
        }

        await Playlists.SaveAsync(PlaylistAnchor(solution), playlist, CancellationToken.None).ConfigureAwait(true);
        TestExplorer.SetPlaylists(Playlists.Load(PlaylistAnchor(solution)), playlist.Name);
    }

    public async Task RemoveFromPlaylistAsync(Playlist playlist, IReadOnlyList<string> keys)
    {
        if (Solutions.Solution is not { } solution)
        {
            return;
        }

        var updated = playlist with { Tests = [.. playlist.Tests.Except(keys, StringComparer.Ordinal)] };
        await Playlists.SaveAsync(PlaylistAnchor(solution), updated, CancellationToken.None).ConfigureAwait(true);
        TestExplorer.SetPlaylists(Playlists.Load(PlaylistAnchor(solution)), updated.Name);
    }

    public async Task DeletePlaylistAsync()
    {
        if (Solutions.Solution is not { } solution)
        {
            return;
        }

        var existing = Playlists.Load(PlaylistAnchor(solution));
        if (existing.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.thisSolutionHasNoPlaylists", "This solution has no playlists."), TimeSpan.FromSeconds(4));
            return;
        }

        if (await Palette.ShowAsync([.. existing.Select(p => new QuickPickItem(p.Name) { Tag = p })], Localizer.Get("msg.testing.deletePlaylist", "Delete playlist")).ConfigureAwait(true) is { Tag: Playlist chosen })
        {
            Playlists.Delete(PlaylistAnchor(solution), chosen.Name);
            TestExplorer.SetPlaylists(Playlists.Load(PlaylistAnchor(solution)));
        }
    }

    public async Task ImportVisualStudioPlaylistAsync()
    {
        if (Solutions.Solution is not { } solution || Window is null)
        {
            return;
        }

        if (await Window.PickFileAsync(Localizer.Get("msg.testing.importPlaylist", "Import Playlist"), Localizer.Get("msg.testing.testPlaylists", "Test playlists (.playlist)"), ["*.playlist"]).ConfigureAwait(true) is not { } file)
        {
            return;
        }

        try
        {
            // Read and matched off the UI thread (M56).
            var keys = await Task.Run(() =>
            {
                var document = XDocument.Load(file);
                return Tests.Read(roots => Playlists.ImportVisualStudio(document, roots));
            }).ConfigureAwait(true);
            if (keys.Count == 0)
            {
                Workbench.Notifications.Warning(Localizer.Get("msg.testing.thePlaylistNamesNoTestsThat", "The playlist names no tests that the Test Explorer knows. Build the solution so the tests are discovered, then import it again."));
                return;
            }

            var playlist = new Playlist(Path.GetFileNameWithoutExtension(file), keys);
            await Playlists.SaveAsync(PlaylistAnchor(solution), playlist, CancellationToken.None).ConfigureAwait(true);
            TestExplorer.SetPlaylists(Playlists.Load(PlaylistAnchor(solution)), playlist.Name);
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException or FormatException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.testing.playlistCouldNotBeImported", "The playlist could not be imported: {0}", ex.Message));
        }
    }

    // ------------------------------------------------------------------ TRX

    public async Task ExportTrxAsync()
    {
        if (Window is null)
        {
            return;
        }

        var leaves = await Task.Run(() => Tests.Read(roots => roots.SelectMany(r => r.Leaves()).Where(l => l.Result is not null).ToList())).ConfigureAwait(true);
        if (leaves.Count == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.thereAreNoTestResultsTo", "There are no test results to export."), TimeSpan.FromSeconds(4));
            return;
        }

        var name = $"TestResults-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.trx";
        if (await Window.SaveFileAsync(Localizer.Get("msg.testing.exportTestResults", "Export Test Results"), name, Localizer.Get("msg.testing.testResults", "Test results"), ["*.trx"]).ConfigureAwait(true) is not { } file)
        {
            return;
        }

        try
        {
            var document = await Task.Run(() => Tests.Read(_ => Trx.Export(leaves, "Codalus IDE", DateTimeOffset.Now))).ConfigureAwait(true);
            await using var stream = File.Create(file);
            await document.SaveAsync(stream, SaveOptions.None, CancellationToken.None).ConfigureAwait(true);
            StatusBar.ShowMessage(Localizer.Format("msg.testing.exportedResultsTo", "Exported {0} results to {1}.", leaves.Count, Path.GetFileName(file)), TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.testing.resultsCouldNotBeExported", "The results could not be exported: {0}", ex.Message));
        }
    }

    /// <summary>Saves the latest coverage as a Cobertura report (ADR 0011), for ReportGenerator or CI tools.</summary>
    public async Task ExportCoverageAsync()
    {
        if (Window is null)
        {
            return;
        }

        if (!Tests.Coverage.HasCoverage)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.testing.thereIsNoCoverageToExport", "There is no coverage to export."), TimeSpan.FromSeconds(4));
            return;
        }

        if (await Window.SaveFileAsync(Localizer.Get("coverageResults.exportCoverage", "Export Coverage"), "coverage.cobertura.xml", Localizer.Get("msg.testing.coberturaCoverage", "Cobertura coverage"), ["*.xml"]).ConfigureAwait(true) is not { } file)
        {
            return;
        }

        try
        {
            var document = Tests.Coverage.ToCobertura();
            await using var stream = File.Create(file);
            await document.SaveAsync(stream, SaveOptions.None, CancellationToken.None).ConfigureAwait(true);
            StatusBar.ShowMessage(Localizer.Format("msg.testing.exportedCoverageTo", "Exported coverage to {0}.", Path.GetFileName(file)), TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.testing.coverageCouldNotBeExported", "The coverage could not be exported: {0}", ex.Message));
        }
    }

    public async Task ImportTrxAsync()
    {
        if (Window is not null && await Window.PickFileAsync(Localizer.Get("msg.testing.importTestResults", "Import Test Results"), Localizer.Get("msg.testing.testResults", "Test results"), ["*.trx"]).ConfigureAwait(true) is { } file)
        {
            await ImportTrxAsync(file).ConfigureAwait(true);
        }
    }

    /// <summary>Applies a TRX file's results to the tests they name, read and matched off the UI thread (M56).</summary>
    internal async Task ImportTrxAsync(string file)
    {
        try
        {
            var (imported, unmatched) = await Task.Run(() =>
            {
                var imported = Trx.Import(XDocument.Load(file), "import");
                return (imported, Tests.ApplyImported(Path.GetFileName(file), imported));
            }).ConfigureAwait(true);
            Layout.ShowToolWindow(TestExplorerViewModel.ToolWindowId, focus: false);
            var message = Localizer.Format("msg.testing.importedResults", "Imported {0} of {1} results from {2}.", imported.Count - unmatched.Count, imported.Count, Path.GetFileName(file));
            if (unmatched.Count > 0)
            {
                message += " " + Localizer.Format("msg.testing.unmatchedResults", "{0} name tests that are not in this solution (or not discovered yet).", unmatched.Count);
            }

            Workbench.Notifications.Info(message);
        }
        catch (Exception ex) when (ex is IOException or System.Xml.XmlException or FormatException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.testing.resultsCouldNotBeImported", "The results could not be imported: {0}", ex.Message));
        }
    }
}
