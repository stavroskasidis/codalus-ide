using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Codalus.Shell.Controls;
using Codalus.Shell.Docking;
using Codalus.Shell.Theming;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Settings;

namespace Codalus.Shell.Infrastructure;

/// <summary>
/// The UI gallery (M34d, D25): every tool window, the main documents and the window's chrome, photographed in Classic's
/// Blue, Light, Dark and High Contrast and Harbor's Light, Dark and High contrast (M34h), empty (before a solution
/// opens), with data (the Testing solution after its tests ran) and in an error state (errors in the Error List and the
/// build output, a failed test's details). The pictures
/// go to <c>logs/gallery</c> with an index, <c>index.md</c>, for the maintainer's review; eng/smoke-test.sh copies them
/// next to the report.
/// </summary>
internal sealed partial class SmokeTest
{
    private readonly SortedDictionary<string, SortedDictionary<string, string>> _gallery = new(StringComparer.Ordinal);

    private string GalleryFolder => Path.Combine(shell.Paths.Logs, "gallery");

    /// <summary>Every tool window, empty: no solution is open yet; and M34g's views in their states without one.</summary>
    private async Task GalleryEmptyStepAsync()
    {
        await GalleryToolWindowsAsync("empty").ConfigureAwait(true);
        await GalleryNewViewsEmptyAsync().ConfigureAwait(true);
        await GalleryControlSetAsync().ConfigureAwait(true); // M34h
        WriteGalleryIndex();
    }

    /// <summary>Every tool window with data, the documents, the chrome, and the error states.</summary>
    private async Task GalleryDataStepAsync()
    {
        // The Output window shows the build's output, its lines colored by what they report (M34h).
        shell.Output.Selected = shell.Builds.Channel;
        // AI Chat with the ai.chat step's conversation (M34h), as it looks with AI on: the composer under it. Nothing is
        // asked, so nothing is sent; AI goes back off after the pictures.
        var aiOn = shell.AiChat.HasTurns && shell.Ai.State == Workbench.Ai.AiState.Off;
        if (aiOn)
        {
            await shell.Workbench.Settings.SetAsync(Workbench.Ai.AiService.EnabledSetting, true, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
            await shell.Workbench.Settings.SetAsync(Workbench.Ai.AiService.ProviderSetting, "openai", SettingScope.User, CancellationToken.None).ConfigureAwait(true);
            await WaitAsync(() => shell.AiChat.IsOn, "AI is on for AI Chat's picture").ConfigureAwait(true);
        }

        // M34h: Find Results and the HTTP Response as the designs show them, cleared after their pictures, so the later
        // steps (web.http's screenshot, the website's) don't show the sample requests and searches.
        var httpOpen = shell.Layout.IsVisible(HttpResponseViewModel.ToolWindowId);
        try
        {
            await GallerySampleResultsAsync().ConfigureAwait(true);
            await GalleryToolWindowsAsync("data").ConfigureAwait(true);
            if (aiOn)
            {
                await GalleryAiChatAsync().ConfigureAwait(true);
            }
        }
        finally
        {
            ClearGallerySampleResults(httpOpen);
            if (aiOn)
            {
                await shell.Workbench.Settings.SetAsync(Workbench.Ai.AiService.EnabledSetting, (System.Text.Json.JsonElement?)null, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
                await shell.Workbench.Settings.SetAsync(Workbench.Ai.AiService.ProviderSetting, (System.Text.Json.JsonElement?)null, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
            }
        }

        // Documents and the window's chrome: tabs pinned, previewed and colored by project, a tool window focused so the
        // selected document tab is the one of a pane without the focus.
        var sources = Directory.EnumerateFiles(_testing, "*.cs", SearchOption.AllDirectories)
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Take(3).ToList();
        foreach (var (file, index) in sources.Select((f, i) => (f, i)))
        {
            await shell.OpenFileAsync(file, preview: index == sources.Count - 1).ConfigureAwait(true);
        }

        if (shell.Layout.Documents.FirstOrDefault() is { } first)
        {
            shell.Layout.SetPinned(first, true);
        }

        await shell.Workbench.Settings.SetAsync(ShellHost.ColorTabsByProjectSetting, true, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
        await GalleryThemesAsync(async theme =>
        {
            shell.Layout.ShowToolWindow(SolutionExplorerViewModel.ToolWindowId, focus: true);
            await SettleAsync().ConfigureAwait(true);
            GalleryShot("window", "data", theme, null);
            if (shell.ActiveEditor?.Controller is { } editor)
            {
                editor.Editor.TextArea.Focus();
                await SettleAsync().ConfigureAwait(true);
                GalleryShot("window-editor-focused", "data", theme, null);
            }
        }).ConfigureAwait(true);
        await shell.Workbench.Settings.SetAsync(ShellHost.ColorTabsByProjectSetting, (System.Text.Json.JsonElement?)null, SettingScope.User, CancellationToken.None).ConfigureAwait(true);

        var documents = new List<(string Name, Func<ShellDocument?> Open)>
        {
            ("options", () => { shell.OpenSettings(); return shell.Layout.ActiveDocument; }),
            ("keyboard-shortcuts", () =>
            {
                // M34h: a command with a key binding selected, so the picture shows the selection's colors.
                shell.OpenKeyboardShortcuts();
                if (shell.Layout.ActiveDocument is KeyboardShortcutsDocument shortcuts)
                {
                    shortcuts.ViewModel.Selected = shortcuts.ViewModel.Rows.FirstOrDefault(r => r.KeyLabel.Length > 0) ?? shortcuts.ViewModel.Rows.FirstOrDefault();
                }

                return shell.Layout.ActiveDocument;
            }),
            ("project-properties", () => shell.OpenProjectProperties(shell.Solutions.Projects.Keys.FirstOrDefault()) is null ? null : shell.Layout.ActiveDocument),
            ("nuget", () => shell.OpenPackageManager(shell.Solutions.Projects.Keys.FirstOrDefault()) is null ? null : shell.Layout.ActiveDocument),
            ("configuration-manager", () => shell.OpenConfigurationManager() is null ? null : shell.Layout.ActiveDocument),
            ("add-new-item", () => shell.OpenAddNewItem(shell.Solutions.Projects.Keys.FirstOrDefault()) is null ? null : shell.Layout.ActiveDocument), // M34's final pass
            ("templates", () => { shell.OpenTemplateManager(); return shell.Layout.ActiveDocument; }),
            ("environment", () => { shell.OpenCheckEnvironment(); return shell.Layout.ActiveDocument; }),
        };
        foreach (var (name, open) in documents)
        {
            ShellDocument? document;
            try
            {
                document = open();
            }
            catch (Exception ex)
            {
                shell.Workbench.Log.AppendLine($"[smoke] gallery: {name} did not open: {ex.Message}");
                continue;
            }

            if (document is null)
            {
                continue;
            }

            await Task.Delay(1500).ConfigureAwait(true); // documents load their data after they show
            await GalleryThemesAsync(async theme =>
            {
                await SettleAsync().ConfigureAwait(true);
                GalleryShot(name, "data", theme, PaneOf(document));
            }).ConfigureAwait(true);
            shell.Layout.CloseDocument(document);
        }

        // The in-window dialog (M34's final pass; M34h's frame): a preview of changes, the checklist of
        // docs/design/controls/ChecklistDialog.dc.html, a name with an error, a dangerous confirmation, over the window.
        var checklist = new DialogRequest("Generate Constructor", "Members to initialize:", ["OK", "Cancel"])
        {
            Icon = "tools",
            Context = "Person · ICalculatorService.cs",
            Choices =
            [
                new DialogChoice("name", "string Name", true, "property") { Icon = "tools" },
                new DialogChoice("age", "int Age", true, "property") { Icon = "tools" },
                new DialogChoice("mood", "Mood Mood", false, "property") { Icon = "tools" },
                new DialogChoice("tags", "List<string> Tags", false, "property") { Icon = "tools" },
            ],
            Reorderable = true,
        };
        var sdk = new Workbench.Setup.ToolStatus("dotnet", ".NET SDK", true, Workbench.Setup.ToolState.Missing, "Opening, building, running and debugging .NET projects");
        var dialogs = new List<(string Name, DialogRequest Request)>
        {
            ("dialog-preview", new DialogRequest("Preview Changes: Rename", "4 changes in 2 files.", ["Apply", "Cancel"])
            {
                // M34h: a rename's preview as the C# service gives it, context lines included, at the dialog's size.
                Details =
                [
                    new DetailLine("src/Greeter.cs", "header"),
                    new DetailLine("  namespace Greetings;"),
                    new DetailLine("  "),
                    new DetailLine("- public sealed class Greeter(string name)", "removed"),
                    new DetailLine("+ public sealed class Welcomer(string name)", "added"),
                    new DetailLine("  {"),
                    new DetailLine("-     public static Greeter Default { get; } = new(\"world\");", "removed"),
                    new DetailLine("+     public static Welcomer Default { get; } = new(\"world\");", "added"),
                    new DetailLine("  "),
                    new DetailLine("      public string Greet() => $\"Hello, {name}!\";"),
                    new DetailLine("  }"),
                    new DetailLine("src/Program.cs", "header"),
                    new DetailLine("  using Greetings;"),
                    new DetailLine("  "),
                    new DetailLine("- var greeter = new Greeter(args.FirstOrDefault() ?? \"world\");", "removed"),
                    new DetailLine("+ var greeter = new Welcomer(args.FirstOrDefault() ?? \"world\");", "added"),
                    new DetailLine("  Console.WriteLine(greeter.Greet());"),
                    new DetailLine("- Console.WriteLine(Greeter.Default.Greet());", "removed"),
                    new DetailLine("+ Console.WriteLine(Welcomer.Default.Greet());", "added"),
                ],
            }),
            ("dialog-checklist", checklist),
            ("dialog-input", new DialogRequest("Rename", "The new name of the class and its file:", ["Rename", "Cancel"]) { Input = "Gr", Validate = text => text.Length < 3 ? "The name is too short." : null, Icon = "rename", Context = "Greeter · Greeter.cs" }),
            // Exiting with unsaved files (the classic IDE's dialog): two of a project's files under the solution and the project.
            ("dialog-save-changes", ShellHost.SaveChangesRequest(SaveChangesTree.Rows(shell.Solutions.Solution, [.. shell.Solutions.Projects.Values],
                [.. shell.Solutions.Projects.Values.SelectMany(p => p.Items).Where(i => i.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).Take(2)
                    .Select(i => (Path.GetFileName(i.Path), (string?)i.Path))]))),
            ("dialog-confirm", new DialogRequest("Remove Worktree", "Remove the worktree and its folder? Its uncommitted changes are lost.", ["Remove", "Cancel"]) { IsDanger = true }),
            // Ways to pick one of: Install .NET on a Mac whose terminal runs the .pkg's dotnet.
            ("dialog-alternatives", ShellHost.InstallChoice(sdk, Workbench.Setup.InstallPlans.DotnetOptions(sdk, new Workbench.Setup.DotnetInstallFacts(Codalus.Platform.PlatformKind.MacOS, "/Users/you")
            {
                ShellDotnet = "/usr/local/bin/dotnet",
                ShellRoot = Workbench.Setup.InstallPlans.MacPackageRoot,
                Arm64 = true,
            }))),
            // Checkout with uncommitted changes (the classic IDE's question): one file the branch changes too.
            ("dialog-checkout-changes", ShellHost.SwitchChangesQuestion("feature/sign-in", [new Workbench.Git.GitSwitchPreview(3, ["src/Greeter.cs"], [])])),
        };
        foreach (var (name, request) in dialogs)
        {
            _galleryDialog = request;
            var shown = shell.Dialogs.ShowAsync(request);
            await GalleryThemesAsync(async theme =>
            {
                await SettleAsync().ConfigureAwait(true);
                GalleryShot(name, "data", theme, null);
            }).ConfigureAwait(true);
            shell.Dialogs.Cancel();
            await shown.ConfigureAwait(true);
            _galleryDialog = null;
        }

        await GalleryDialogOnMacAsync(checklist).ConfigureAwait(true); // M34h: the buttons in macOS's order

        // Error states: a compile error in the Error List, the failed build's output, a failed test's details. The error goes
        // in a project of the smoke solution (the first of the sources above can be in one it leaves out, depending on the
        // file system's order: then the build was up to date, not failed).
        var broken = Path.Combine(_testing, "src", "Calculator", "Calculator.cs");
        if (await shell.OpenFileAsync(broken, preview: false).ConfigureAwait(true) is { } editorDocument)
        {
            await WaitAsync(() => editorDocument.Controller is not null, "the editor for the error state opens").ConfigureAwait(true);
            var controller = editorDocument.Controller!;
            var original = controller.Model.Text.Text;
            try
            {
                controller.Model.Text.Insert(0, "this is not C#;\n");
                await shell.SaveAllAsync().ConfigureAwait(true);
                await WaitAsync(() => shell.ErrorList.Rows.Count > 0, "the Error List shows the error", 120).ConfigureAwait(true);
                var built = shell.Builds.LastBuild;
                shell.Run("build.buildSolution");
                await WaitAsync(
                    () => shell.Builds.LastBuild is { } b && b != built,
                    () => $"the failing build finishes (building: {shell.Builds.Current?.ToString() ?? "no"}; buildRunning: {shell.Workbench.Context.GetValue("buildRunning") ?? "unset"}; "
                          + $"last build: {shell.Builds.LastBuild?.ToString() ?? "none"}, before it: {built?.ToString() ?? "none"}; "
                          + $"the build host's last message: {shell.Solutions.LastHostMessage ?? "none"}). The Build output:\n{Tail(shell.Builds.Channel.GetText(), 1500)}",
                    300).ConfigureAwait(true);
                Check(shell.Builds.LastBuild is { Result: { Succeeded: false, Errors: > 0 } }, $"the build fails ({shell.Builds.LastBuild?.Result}):\n{Tail(shell.Builds.Channel.GetText(), 1500)}");
                await GalleryThemesAsync(async theme =>
                {
                    // The failed build's output, its errors in the error color (M34h). The Output window and the Error
                    // List share a group: each is shown and settled before its picture (the Output's was the window).
                    shell.Output.Selected = shell.Builds.Channel;
                    shell.Layout.ShowToolWindow(BuiltIns.OutputWindow, focus: true);
                    await SettleAsync().ConfigureAwait(true);
                    GalleryTool(BuiltIns.OutputWindow, "error", theme);
                    shell.Layout.ShowToolWindow(ErrorListViewModel.ToolWindowId, focus: true);
                    await SettleAsync().ConfigureAwait(true);
                    GalleryTool(ErrorListViewModel.ToolWindowId, "error", theme);
                }, settle: true).ConfigureAwait(true);
            }
            finally
            {
                controller.Model.Text.Text = original;
                await shell.SaveAllAsync().ConfigureAwait(true);
            }

            // The edit is undone on disk and in the editor, and saving it (twice) reported no change on disk with unsaved
            // changes: the Linux runner's later pictures showed that warning when the watcher's check ran before the save
            // had remembered the file's time (CodeDocument.SaveAsync now holds the check back).
            var model = controller.Model;
            Check(!model.IsModified && (await Editor.TextFiles.ReadAsync(broken, CancellationToken.None).ConfigureAwait(true)).Text == model.Text.Text && model.Text.Text == original, $"{model.Name}'s edit for the error state is undone and saved");
            var conflict = Localizer.Format("msg.editor.changedOnDiskAndYouHave", "{0} changed on disk, and you have unsaved changes.", model.Name);
            Check(!shell.Workbench.Notifications.Items.Any(n => n.Message == conflict), $"saving {model.Name} didn't report it as changed on disk");
        }

        // A failed test's details: grouped by outcome, the Failed group lists the tests.
        var grouping = shell.TestExplorer.GroupingIndex;
        shell.TestExplorer.GroupingIndex = 2;
        shell.TestExplorer.Refresh();
        if (shell.TestExplorer.Rows.FirstOrDefault(r => r.Label.EndsWith("Fails", StringComparison.Ordinal)) is { } failed)
        {
            shell.TestExplorer.Selected = failed;
            await GalleryThemesAsync(theme =>
            {
                GalleryTool(TestExplorerViewModel.ToolWindowId, "error", theme);
                return Task.CompletedTask;
            }, settle: true).ConfigureAwait(true);
        }

        shell.TestExplorer.GroupingIndex = grouping;

        // M34g: Code Search's results, Options' color theme cards, the Service References document's WCF page.
        await GalleryNewViewsDataAsync().ConfigureAwait(true);

        WriteGalleryIndex();
        Check(_gallery.Count > 20, $"the gallery has every surface ({_gallery.Count} surfaces)");
    }

    /// <summary>Shows each registered tool window in each theme and photographs its pane.</summary>
    private async Task GalleryToolWindowsAsync(string state)
    {
        var ids = shell.Workbench.ToolWindows.All.Select(d => d.Id).ToList();
        var open = ids.Where(shell.Layout.IsVisible).ToHashSet(StringComparer.Ordinal);
        await GalleryThemesAsync(async theme =>
        {
            foreach (var id in ids)
            {
                shell.Layout.ShowToolWindow(id, focus: true);
                await SettleAsync().ConfigureAwait(true);
                GalleryTool(id, state, theme);
            }
        }).ConfigureAwait(true);

        foreach (var id in ids.Where(i => !open.Contains(i)))
        {
            shell.Layout.CloseToolWindow(id);
        }

        WriteGalleryIndex();
    }

    /// <summary>
    /// AI Chat at its design's size (M34h, docs/design/controls/AiChat.dc.html, 556 × 800) in a window of its own, beside
    /// its docked pane's picture, so the two can be compared.
    /// </summary>
    private async Task GalleryAiChatAsync()
    {
        var panel = new Border { Child = new Views.AiChatView { DataContext = shell.AiChat } };
        panel.Bind(Border.BackgroundProperty, panel.GetResourceObservable("Shell.Panel"));
        var host = new Window { Width = 556, Height = 800, Content = panel, ShowInTaskbar = false, Title = shell.Workbench.ToolWindows.All.FirstOrDefault(d => d.Id == AiChatViewModel.ToolWindowId)?.Title ?? AiChatViewModel.ToolWindowId };
        host.Show();
        try
        {
            await GalleryThemesAsync(async theme =>
            {
                await SettleAsync().ConfigureAwait(true);
                GalleryShot("aichat-design", "data", theme, null, host);
            }).ConfigureAwait(true);
        }
        finally
        {
            host.Close();
        }
    }

    /// <summary>Runs <paramref name="body"/> in each gallery theme and restores the user's theme.</summary>
    private async Task GalleryThemesAsync(Func<string, Task> body, bool settle = false)
    {
        var before = shell.Theme.Setting;
        try
        {
            foreach (var theme in s_galleryThemes)
            {
                await shell.Workbench.Settings.SetAsync(ThemeService.SettingKey, theme, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
                await WaitAsync(() => shell.Theme.ActiveTheme == theme, () => ThemeWait(theme)).ConfigureAwait(true);
                if (settle)
                {
                    await SettleAsync().ConfigureAwait(true);
                }

                await body(theme).ConfigureAwait(true);
            }
        }
        finally
        {
            await shell.Workbench.Settings.SetAsync(ThemeService.SettingKey, before, SettingScope.User, CancellationToken.None).ConfigureAwait(true);
        }
    }

    /// <summary>Two frames and a moment for content that loads after it shows.</summary>
    private async Task SettleAsync()
    {
        await RenderedAsync().ConfigureAwait(true);
        await Task.Delay(60).ConfigureAwait(true);
        await RenderedAsync().ConfigureAwait(true);
    }

    private void GalleryTool(string id, string state, string theme)
    {
        if (shell.Layout.ShowToolWindow(id, focus: false) is { } tool)
        {
            GalleryShot(id, state, theme, PaneOf(tool));
        }
    }

    /// <summary>The pane of a dockable: its tool window chrome (caption included) or its document's view.</summary>
    private Visual? PaneOf(Dock.Model.Core.IDockable dockable)
    {
        var pane = window.GetVisualDescendants().OfType<PaneHost>().FirstOrDefault(p => p.Dockable == dockable && p.IsEffectivelyVisible);
        return pane?.FindAncestorOfType<Dock.Avalonia.Controls.ToolChromeControl>() as Visual ?? pane;
    }

    /// <summary>
    /// Saves the window (or <paramref name="target"/>'s part of it) as <c>{surface}-{state}-{theme}.png</c>; another
    /// window of the shell's (the setup window) when <paramref name="top"/> names it.
    /// </summary>
    private void GalleryShot(string surface, string state, string theme, Visual? target, Avalonia.Controls.TopLevel? top = null)
    {
        var name = $"{Slug(surface)}-{state}-{theme}.png";
        HideToasts(name);
        try
        {
            Visual root = top ?? window;
            while (root.GetVisualParent() is { } parent)
            {
                root = parent;
            }

            var scaling = (top ?? window).RenderScaling;
            var dpi = new Vector(96 * scaling, 96 * scaling);
            using var full = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)(root.Bounds.Width * scaling)), Math.Max(1, (int)(root.Bounds.Height * scaling))), dpi);
            full.Render(root);
            var area = new Rect(root.Bounds.Size);
            if (target is not null && target.TranslatePoint(default, root) is { } origin)
            {
                area = new Rect(origin, target.Bounds.Size).Intersect(area);
            }

            if (area.Width < 8 || area.Height < 8)
            {
                return;
            }

            using var picture = new RenderTargetBitmap(new PixelSize((int)(area.Width * scaling), (int)(area.Height * scaling)), dpi);
            using (var context = picture.CreateDrawingContext(true))
            {
                context.DrawImage(full, area, new Rect(area.Size));
            }

            Directory.CreateDirectory(GalleryFolder);
            picture.Save(Path.Combine(GalleryFolder, name), PngBitmapEncoderOptions.Default);
            var key = $"{surface} ({state})";
            if (!_gallery.TryGetValue(key, out var themes))
            {
                _gallery[key] = themes = new SortedDictionary<string, string>(StringComparer.Ordinal);
            }

            themes[theme] = name;
        }
        catch (Exception ex)
        {
            // In the smoke test's output too: a picture missing from a run's gallery said nothing there (WSL, 2026-10-30).
            shell.Workbench.Log.AppendLine($"[smoke] Gallery picture {name} failed: {ex.Message}");
            Console.Out.WriteLine($"  (gallery picture {name} failed: {ex.GetType().Name}: {ex.Message})");
        }
    }

    /// <summary>
    /// A theme wait's words, with what the theme service and the settings had when it timed out: the light theme never
    /// applied in the control set's loop on WSL (2026-10-30), and nothing said why.
    /// </summary>
    private string ThemeWait(string theme)
    {
        var settings = shell.Workbench.Settings;
        return $"the {theme} theme applies (the setting {shell.Theme.Setting}, its value {settings.GetString(ThemeService.SettingKey, "(default)")}, "
            + $"the active theme {shell.Theme.ActiveTheme}, the preview {shell.Theme.PreviewTheme ?? "none"}, the settings' diagnostics: "
            + (settings.Diagnostics.Count == 0 ? "none" : string.Join("; ", settings.Diagnostics)) + ")";
    }

    /// <summary>index.md: one row per surface and state, a picture per theme.</summary>
    private void WriteGalleryIndex()
    {
        if (_gallery.Count == 0)
        {
            return;
        }

        var text = new StringBuilder();
        text.AppendLine("# UI gallery");
        text.AppendLine();
        text.AppendLine($"Codalus IDE {ShellInfo.Version} on {System.Runtime.InteropServices.RuntimeInformation.OSDescription}: every surface in each theme, empty, with data and in an error state (M34d, D25).");
        text.AppendLine($"Themes: {string.Join(", ", s_galleryThemes.Select(t => $"{ThemeService.Title(t)} (`{t}`)"))}. A picture is `{{surface}}-{{state}}-{{theme}}.png`.");
        text.AppendLine();
        text.AppendLine("| Surface | " + string.Join(" | ", s_galleryThemes.Select(ThemeService.Title)) + " |");
        text.AppendLine("|---|" + string.Concat(Enumerable.Repeat("---|", s_galleryThemes.Length)));
        foreach (var (surface, themes) in _gallery)
        {
            text.Append("| ").Append(surface).Append(" |");
            foreach (var theme in s_galleryThemes)
            {
                text.Append(themes.TryGetValue(theme, out var file) ? $" [{theme}]({file}) |" : " |");
            }

            text.AppendLine();
        }

        Directory.CreateDirectory(GalleryFolder);
        File.WriteAllText(Path.Combine(GalleryFolder, "index.md"), text.ToString());
    }
}
