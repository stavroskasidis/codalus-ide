using System.Text.RegularExpressions;
using Codalus.LanguageServices.Protocol;
using Codalus.Projects.Protocol;
using Codalus.Shell.Editor;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Projects;

namespace Codalus.Shell;

/// <summary>
/// Find in Files and Replace in Files: the Find and Replace window (<see cref="FindReplaceViewModel"/>) over the
/// documents and its results in Find Results. Replace All goes through <see cref="ApplyWorkspaceEditAsync"/>, so open
/// documents change in the editor (undoable, unsaved) and the others on disk.
/// </summary>
public sealed partial class ShellHost
{
    public FindReplaceViewModel FindReplace { get; private set; } = null!;

    /// <summary>What the editors' find boxes and Find and Replace share (as in the classic IDE).</summary>
    public FindOptionsState FindState { get; } = new();

    private void InitializeFindInFiles()
    {
        FindResults = new FindResultsViewModel(FilesToSearchAsync, OpenFindResultAsync);
        FindResults.ShowRequested += (_, _) => Layout.ShowToolWindow(FindResultsViewModel.ToolWindowId, focus: false);
        FindResults.RootFolder = () => Solutions.Solution?.Directory;
        FindReplace = new FindReplaceViewModel(
            FindResults,
            () => Window is { } window ? window.PickFolderAsync(Localizer.Get("msg.findInFiles.lookInFolder", "Look in Folder")) : Task.FromResult<string?>(null),
            ReplaceAllInFilesAsync,
            ReplaceInFileAsync,
            FindState)
        {
            Scopes = () => Solutions.Solution is { IsFolder: true } ? FindScopes.ForFolder(CurrentDirectory()) : FindScopes.All,
        };
    }

    /// <summary>
    /// The find box's scopes, narrowest first as in the classic IDE's: the selection, the current document, the open
    /// documents, then Find and Replace's wider ones, and the folders it browsed to.
    /// </summary>
    public IReadOnlyList<string> FindBoxScopes
    {
        get
        {
            List<string> scopes = [FindScopes.Selection, FindScopes.CurrentDocument, FindScopes.OpenDocuments];
            if (FindReplace is { } window)
            {
                scopes.AddRange(window.Scopes().Reverse().Where(s => !scopes.Contains(s, StringComparer.Ordinal)));
                scopes.AddRange(window.LookInOptions.Where(o => !FindScopes.IsScope(o)));
            }

            return scopes;
        }
    }

    /// <summary>
    /// The find box past its document's matches, with a scope of several files: the next file of the scope (in Find in
    /// Files' order, wrapping around) with a match, opened at it. The files are read off the UI thread, one at a time,
    /// until one matches.
    /// </summary>
    public async Task<bool> FindInScopeAsync(string? path, bool backwards, bool focusBox)
    {
        var options = FindState.Options;
        if (options.Query.Length == 0 || !FindScopes.IsWide(options.LookIn))
        {
            return false;
        }

        Regex regex;
        FilesToSearch search;
        try
        {
            regex = options.CreateRegex();
            search = await FilesToSearchAsync(options, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }

        var (files, openTexts) = search;
        var at = path is null ? -1 : files.ToList().FindIndex(f => SolutionService.PathComparer.Equals(f, path));
        var order = Enumerable.Range(1, files.Count - (at < 0 ? 0 : 1))
            .Select(step => at < 0 ? (backwards ? files.Count - step : step - 1) : ((at + (backwards ? -step : step)) % files.Count + files.Count) % files.Count)
            .Select(i => files[i])
            .ToList();
        var found = await Task.Run(async () =>
        {
            foreach (var file in order)
            {
                string text;
                try
                {
                    text = openTexts.TryGetValue(file, out var open) ? open : await File.ReadAllTextAsync(file).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                if (text.Contains('\0', StringComparison.Ordinal))
                {
                    continue;
                }

                var source = FindText.Of(text);
                Match? match = null;
                try
                {
                    for (var m = regex.Match(source.Text); m.Success; m = m.NextMatch())
                    {
                        if (m.Length > 0)
                        {
                            match = m;
                            if (!backwards)
                            {
                                break;
                            }
                        }
                    }
                }
                catch (RegexMatchTimeoutException)
                {
                    continue;
                }

                if (match is not null)
                {
                    var start = source.OriginalOffset(match.Index);
                    return (File: file, Position: source.PositionOf(match.Index), Length: source.OriginalOffset(match.Index + match.Length) - start);
                }
            }

            return default((string File, Position Position, int Length)?);
        }).ConfigureAwait(true);

        if (found is not { } hit || await OpenFileAsync(hit.File, preview: false, textEditor: true).ConfigureAwait(true) is not { } view)
        {
            return false;
        }

        void Show(CodeEditorController controller)
        {
            controller.Search.Open();
            controller.Navigate(hit.Position, hit.Length);
            if (focusBox)
            {
                controller.Search.Reactivate();
            }
        }

        if (view.Controller is { } ready)
        {
            Show(ready);
        }
        else
        {
            view.Navigate(hit.Position, hit.Length);
            void OnAttached(object? sender, EventArgs e)
            {
                view.ControllerAttached -= OnAttached;
                if (view.Controller is { } controller)
                {
                    Show(controller);
                }
            }

            view.ControllerAttached += OnAttached;
        }

        return true;
    }

    /// <summary>The find box's Replace All with a scope of several files: Find and Replace's, with its confirmation.</summary>
    public async Task ReplaceAllInScopeAsync()
    {
        var options = FindState.Options;
        if (options.Query.Length == 0)
        {
            return;
        }

        try
        {
            _ = options.CreateRegex();
        }
        catch (ArgumentException)
        {
            return;
        }

        FindOptionsState.Remember(FindState.QueryHistory, options.Query);
        FindOptionsState.Remember(FindState.ReplaceHistory, FindState.ReplaceWith);
        await ReplaceAllInFilesAsync(options, FindState.ReplaceWith).ConfigureAwait(true);
    }

    /// <summary>The active document's folder (Look in's current directory), or null without one on disk.</summary>
    private string? CurrentDirectory() =>
        ActiveEditor?.Model is { IsReadOnly: false, Path: { } path } && Path.IsPathRooted(path) ? Path.GetDirectoryName(path) : null;

    /// <summary>Ctrl+Shift+F: Find and Replace on Find in Files, with the editor's selection to find.</summary>
    public void FindInFiles() => FindReplace.Open(SelectedTextToFind(), replace: false);

    /// <summary>Ctrl+Shift+H: Find and Replace on Replace in Files.</summary>
    public void ReplaceInFiles() => FindReplace.Open(SelectedTextToFind(), replace: true);

    private string? SelectedTextToFind()
    {
        var selection = ActiveEditor?.Controller?.Editor.TextArea.Selection;
        return selection is { IsEmpty: false, IsMultiline: false } ? selection.GetText() : null;
    }

    /// <summary>
    /// The files a search looks in: its scope's, with its file types applied (except to the current document), and their
    /// open texts, gathered off the UI thread (<see cref="GatherAsync"/>). In folder mode the entire workspace is the
    /// folder's files on disk (the loaded projects', if any, are among them).
    /// </summary>
    private Task<FilesToSearch> FilesToSearchAsync(FindInFilesOptions options, CancellationToken cancellationToken)
    {
        var filter = new FileTypeFilter(options.FileTypes);
        var root = Solutions.Solution?.Directory;
        var folderMode = Solutions.Solution?.IsFolder == true;
        switch (options.LookIn)
        {
            case FindScopes.EntireSolution or FindScopes.EntireWorkspace:
                return GatherAsync(folderMode ? FolderFiles(root!, filter, root) : SearchableFiles(), path => filter.Matches(path, root), mustExist: !folderMode, cancellationToken);

            case FindScopes.CurrentProject:
                return GatherAsync(CurrentProjectFiles(filter, folderMode ? root : null), path => filter.Matches(path, root), mustExist: true, cancellationToken);

            case FindScopes.CurrentDocument:
                var document = ActiveEditor is { } editor && !editor.Model.IsReadOnly ? editor.Model.Path : null;
                return GatherAsync(() => document is null ? [] : [document], null, mustExist: false, cancellationToken);

            case FindScopes.OpenDocuments:
                List<string> open = [.. _models.Values.Where(m => !m.IsReadOnly).Select(m => m.Path)];
                return GatherAsync(() => open, path => filter.Matches(path, root), mustExist: false, cancellationToken);

            default:
                // A folder that was browsed to, or the current directory: the folder and its subfolders.
                var folder = FindScopes.IsCurrentDirectory(options.LookIn, out var current) ? current : options.LookIn;
                if (!Directory.Exists(folder))
                {
                    throw new DirectoryNotFoundException($"The folder '{folder}' doesn't exist.");
                }

                return GatherAsync(FolderFiles(folder, filter, folder), path => filter.Matches(path, folder), mustExist: false, cancellationToken);
        }
    }

    /// <summary>
    /// The files in <paramref name="folder"/> and its subfolders, listed when called (off the UI thread), without going
    /// into the folders <paramref name="filter"/> leaves out whole (<c>bin</c>, <c>obj</c>, <c>.git</c> with the default
    /// file types), or into links.
    /// </summary>
    private static Func<IEnumerable<string>> FolderFiles(string folder, FileTypeFilter filter, string? root) => () => WalkFolder(folder, filter, root);

    private static IEnumerable<string> WalkFolder(string folder, FileTypeFilter filter, string? root)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.TryPop(out var directory))
        {
            List<string> files, directories;
            try
            {
                files = [.. Directory.EnumerateFiles(directory, "*", options)];
                directories = [.. Directory.EnumerateDirectories(directory, "*", options)];
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue; // gone, or not readable
            }

            foreach (var file in files)
            {
                yield return file;
            }

            foreach (var child in directories)
            {
                if (!filter.ExcludesFolder(child, root))
                {
                    pending.Push(child);
                }
            }
        }
    }

    /// <summary>
    /// The active document's project's files (its items and the project file), listed when called (off the UI thread), or
    /// none. In folder mode (<paramref name="workspace"/>), a document no loaded project has is in the project whose file
    /// is nearest above it in the folder, as in the classic IDE's Open Folder: that project's folder is searched.
    /// </summary>
    private Func<IEnumerable<string>> CurrentProjectFiles(FileTypeFilter filter, string? workspace)
    {
        var path = ActiveEditor?.Model.Path;
        var projects = Solutions.Projects.Values;
        return () =>
        {
            if (ProjectListing(projects, path) is { } project)
            {
                return project.Items.Where(i => i.Kind != "Folder").Select(i => i.Path).Prepend(project.Path);
            }

            return workspace is not null && path is not null && NearestProjectFolder(path, workspace) is { } folder
                ? WalkFolder(folder, filter, workspace)
                : [];
        };
    }

    /// <summary>The folder of the project file nearest above <paramref name="path"/>, up to <paramref name="workspace"/>, or null.</summary>
    private static string? NearestProjectFolder(string path, string workspace)
    {
        var top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(workspace));
        for (var folder = Path.GetDirectoryName(Path.GetFullPath(path)); folder is not null && Codalus.Workbench.FileSystem.FileSystems.IsUnder(folder, top); folder = Path.GetDirectoryName(folder))
        {
            try
            {
                if (Directory.EnumerateFiles(folder, "*proj").Any(SolutionTree.IsProjectFile))
                {
                    return folder;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>The first of <paramref name="projects"/> that is <paramref name="path"/> or lists it.</summary>
    private static ProjectInfo? ProjectListing(IEnumerable<ProjectInfo> projects, string? path) =>
        path is null ? null : projects.FirstOrDefault(p =>
            SolutionService.PathComparer.Equals(p.Path, path) || p.Items.Any(i => SolutionService.PathComparer.Equals(i.Path, path)));

    /// <summary>Opens a result in the text editor with the match selected.</summary>
    private async Task OpenFindResultAsync(string path, Position position, int length)
    {
        if (await OpenFileAsync(path, preview: false, textEditor: true).ConfigureAwait(true) is { } view)
        {
            view.Navigate(position, length);
        }
    }

    /// <summary>
    /// Replace: replaces <paramref name="row"/>'s match in its document (opened, undoable) and returns the row's line
    /// with its next match, or marked replaced when it has none; null when the text there no longer matches. A match
    /// over several lines may add or remove lines (<see cref="FindResultRow.LinesAdded"/>).
    /// </summary>
    private async Task<FindResultRow?> ReplaceInFileAsync(FindInFilesOptions options, FindResultRow row, string replaceWith)
    {
        var regex = options.CreateRegex();
        if (await OpenFileAsync(row.Path, preview: false, textEditor: true).ConfigureAwait(true) is not { Model: { IsReadOnly: false } model } view
            || row.Line > model.Text.LineCount)
        {
            return null;
        }

        var text = FindText.Of(model.Text.Text);
        var line = row.Line - 1;
        var at = line < text.LineCount && row.Column <= text.LineLength(line) ? text.LineStart(line) + row.Column : -1;
        var match = at >= 0 ? regex.Match(text.Text, at) : System.Text.RegularExpressions.Match.Empty;
        if (!match.Success || match.Index != at || match.Length == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.findInFiles.theTextAtThisResultChanged", "The text at this result changed; it was not replaced."), TimeSpan.FromSeconds(4));
            return null;
        }

        var replacement = options.Replacement(match, replaceWith);
        var lines = model.Text.LineCount;
        var start = text.OriginalOffset(match.Index);
        model.Text.Replace(start, text.OriginalOffset(match.Index + match.Length) - start, text.ForFile(replacement));
        var added = model.Text.LineCount - lines;

        var after = FindText.Of(model.Text.Text);
        var resume = Math.Min(match.Index + FindText.Of(replacement).Text.Length, after.Text.Length);
        var next = regex.Match(after.Text, resume);
        while (next.Success && next.Length == 0)
        {
            next = next.NextMatch();
        }

        if (next.Success && after.LineOf(next.Index) == line && after.RowOf(row.Path, regex, line) is { } rest)
        {
            var nextStart = after.OriginalOffset(next.Index);
            return rest with { Column = next.Index - after.LineStart(line), Length = after.OriginalOffset(next.Index + next.Length) - nextStart, LinesAdded = added };
        }

        view.Navigate(after.PositionOf(resume));
        return new FindResultRow(row.Path, row.Line, row.Column, replacement.Length, after.LineText(line).Trim(), false) { IsReplaced = true, LinesAdded = added };
    }

    /// <summary>Replace All: every match in the scope's files, after a confirmation; the changed lines go to Find Results.</summary>
    private async Task ReplaceAllInFilesAsync(FindInFilesOptions options, string replaceWith)
    {
        var regex = options.CreateRegex();
        IReadOnlyList<string> files;
        IReadOnlyDictionary<string, string> openTexts;
        try
        {
            (files, openTexts) = await FilesToSearchAsync(options, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(ex.Message);
            return;
        }

        StatusBar.ShowMessage(Localizer.Format("msg.findInFiles.searchingFiles", "Searching {0} files…", files.Count));
        ReplacementPlan plan;
        try
        {
            plan = await PlanReplacementsAsync(files, openTexts, regex, options, replaceWith, CancellationToken.None).ConfigureAwait(true);
        }
        catch (RegexMatchTimeoutException)
        {
            StatusBar.ClearMessage();
            Workbench.Notifications.Error(Localizer.Get("findWidget.tooSlow", "The expression takes too long"));
            return;
        }

        StatusBar.ClearMessage();
        var (changes, rows, occurrences, _) = plan;

        if (changes.Count > 0)
        {
            var notOpen = changes.Count(c => DocumentUris.ToPath(c.TextDocument.Uri) is { } path && !_models.ContainsKey(path));
            var message = Localizer.Format("msg.findInFiles.replaceOccurrencesOfWithIn", "Replace {0} occurrence(s) of \"{1}\" with \"{2}\" in {3} file(s)?", occurrences, options.Query, replaceWith, changes.Count);
            if (notOpen > 0)
            {
                message += " " + Localizer.Format("msg.findInFiles.filesThatArentOpenWillBe", "{0} file(s) that aren't open will be changed on disk, which can't be undone.", notOpen);
            }

            if (!await Dialogs.ConfirmAsync(Localizer.Get("msg.findInFiles.replaceAll", "Replace All"), message, Localizer.Get("msg.findInFiles.replaceAll", "Replace All")).ConfigureAwait(true))
            {
                return;
            }

            await ApplyWorkspaceEditAsync(new WorkspaceEdit([.. changes])).ConfigureAwait(true);
        }

        FindResults.ShowReplaced(options, replaceWith, rows, occurrences, changes.Count);
    }

    /// <summary>
    /// Replace All's edits: per file, an edit per match (a regular expression's may span lines), the lines they leave
    /// changed (with their new text), and how many matches there were.
    /// </summary>
    private sealed record ReplacementPlan(List<TextDocumentEdit> Changes, List<FindResultRow> Rows, int Occurrences, Dictionary<string, int> PerFile);

    /// <summary>
    /// What Replace All changes in <paramref name="files"/> (their open texts as edited), worked out off the UI thread:
    /// binary files and those that can't be read are left out. Shared by Replace All and the agents' replace_in_files.
    /// Throws <see cref="RegexMatchTimeoutException"/> when the pattern runs too long on a file.
    /// </summary>
    private static Task<ReplacementPlan> PlanReplacementsAsync(IReadOnlyList<string> files, IReadOnlyDictionary<string, string> openTexts, Regex regex, FindInFilesOptions options, string replaceWith, CancellationToken cancellationToken) =>
        Task.Run(async () =>
        {
            var changes = new List<TextDocumentEdit>();
            var rows = new List<FindResultRow>();
            var perFile = new Dictionary<string, int>(SolutionService.PathComparer);
            var occurrences = 0;
            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string original;
                try
                {
                    original = openTexts.TryGetValue(file, out var open) ? open : await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    continue;
                }

                if (original.Contains('\0', StringComparison.Ordinal))
                {
                    continue; // binary
                }

                var text = FindText.Of(original);
                var edits = new List<TextEdit>();
                var replaced = new System.Text.StringBuilder();
                var spans = new List<(int Start, int Length)>(); // the replacements in the new text
                var last = 0;
                for (var match = regex.Match(text.Text); match.Success; match = match.NextMatch())
                {
                    if (match.Length == 0)
                    {
                        continue;
                    }

                    var replacement = FindText.Of(options.Replacement(match, replaceWith)).Text;
                    if (string.Equals(replacement, match.Value, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    replaced.Append(text.Text, last, match.Index - last);
                    spans.Add((replaced.Length, replacement.Length));
                    replaced.Append(replacement);
                    last = match.Index + match.Length;
                    edits.Add(new TextEdit(new LanguageServices.Protocol.Range(text.PositionOf(match.Index), text.PositionOf(last)), text.ForFile(replacement)));
                }

                if (edits.Count == 0)
                {
                    continue;
                }

                replaced.Append(text.Text, last, text.Text.Length - last);
                occurrences += edits.Count;
                perFile[file] = edits.Count;
                changes.Add(new TextDocumentEdit(new OptionalVersionedTextDocumentIdentifier(DocumentUris.FromPath(file), null), [.. edits]));

                // A row per line a replacement starts on, in the new text, at its first replacement there.
                var after = FindText.Of(replaced.ToString());
                var shown = -1;
                foreach (var (start, length) in spans)
                {
                    var line = after.LineOf(start);
                    if (line != shown)
                    {
                        shown = line;
                        rows.Add(new FindResultRow(file, line + 1, start - after.LineStart(line), text.ForFile(after.Text.Substring(start, length)).Length, after.LineText(line).Trim(), false));
                    }
                }
            }

            return new ReplacementPlan(changes, rows, occurrences, perFile);
        }, cancellationToken);
}
