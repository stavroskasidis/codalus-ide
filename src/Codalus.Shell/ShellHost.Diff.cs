using Codalus.LanguageServices.Protocol;
using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Shell.Views;
using Codalus.Workbench.Settings;

namespace Codalus.Shell;

/// <summary>
/// The diff document (#86, D45): what it needs from the shell to color its sides like the editor (the grammars, the
/// languages of files, the open documents and their language services).
/// </summary>
public sealed partial class ShellHost
{
    private DiffServices? _diffServices;

    /// <summary>The services of diff documents and merge editors.</summary>
    public DiffServices DiffServices => _diffServices ??= new DiffServices(this)
    {
        LanguageOf = path => CodeColors.LanguageOf(path),
        OpenDocument = OpenDocumentOf,
        OpenEditor = path => OpenDocumentOf(path) is { } model ? Layout.Documents.OfType<CodeEditorDocument>().FirstOrDefault(d => d.Model == model)?.Controller : null,
        SemanticTokensAsync = SemanticTokensForAsync,
        SemanticTokensInAsync = (path, text, start, end, ct) => SemanticTokensForAsync(path, text, (start, end), ct),
        SaveAsync = model => SaveAsync(model),
        ShowDialogAsync = request => Dialogs.ShowAsync(request),
        ShowMessage = message => Workbench.Notifications.Warning(message),
        DiscardAllAsync = (path, unsavedEditsLost) => DiscardAsync(path, unsavedEditsLost),
        AcquireDocumentAsync = AcquireDiffDocumentAsync,
        ReleaseDocument = ReleaseModel,
        RunLensAsync = RunDiffLensAsync,
    };

    /// <summary>A working-tree diff holds its file's document (its language service then knows the file), or null when it can't be read.</summary>
    private async Task<CodeDocument?> AcquireDiffDocumentAsync(string path)
    {
        try
        {
            return await AcquireModelAsync(path).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A diff's CodeLens click: the file opens at the lens's position, and its command runs there (as in the editor).</summary>
    private async Task RunDiffLensAsync(string path, Position position, string commandId)
    {
        if (await OpenFileAsync(path, at: position).ConfigureAwait(true) is not null)
        {
            Run(commandId);
        }
    }

    /// <summary>A diff document closed: it lets go of the document it held for its language service.</summary>
    private static void OnDiffClosed(Docking.ShellDocument document)
    {
        if (document is DiffDocument diff)
        {
            diff.ViewModel.Close();
        }
    }

    /// <summary>The language service of a file (or of every file: null) started or knows more: the diffs' insights ask again.</summary>
    private void RefreshDiffInsights(CodeDocument? model = null)
    {
        foreach (var diff in Layout.Documents.OfType<DiffDocument>())
        {
            if (model is null || diff.ViewModel.Insights?.Model == model)
            {
                diff.ViewModel.RefreshInsights();
            }
        }
    }

    /// <summary>The diff documents of a file's working tree (they show its open buffer).</summary>
    private IEnumerable<DiffDocument> WorkingTreeDiffsOf(string path) =>
        Layout.Documents.OfType<DiffDocument>().Where(d => d.ViewModel is { IsGitDiff: true, Staged: false } vm && Codalus.Workbench.Projects.SolutionService.PathComparer.Equals(vm.Path, path));

    /// <summary>An open document's edits and saves refresh its working-tree diffs (D45 question 11), after a pause.</summary>
    private void TrackForDiffs(CodeDocument model)
    {
        model.ContentChanged += (_, _) => Ui.Post(() => ReloadDiffs(WorkingTreeDiffsOf(model.Path), TimeSpan.FromMilliseconds(500)));
        model.Saved += (_, _) => Ui.Post(() => ReloadDiffs(WorkingTreeDiffsOf(model.Path), TimeSpan.FromMilliseconds(100)));
    }

    /// <summary>The index or the status changed: every Git diff reads its texts again, after a pause.</summary>
    private void ReloadGitDiffs() => ReloadDiffs(Layout.Documents.OfType<DiffDocument>().Where(d => d.ViewModel.IsGitDiff), TimeSpan.FromMilliseconds(300));

    private static void ReloadDiffs(IEnumerable<DiffDocument> documents, TimeSpan delay)
    {
        foreach (var document in documents.ToList())
        {
            document.ViewModel.RequestReload(delay);
        }
    }

    /// <summary>The context keys of the staging commands: what the active diff allows.</summary>
    private void UpdateDiffContext()
    {
        var vm = (Layout.ActiveDocument as DiffDocument)?.ViewModel;
        Workbench.Context.Set("diffCanStage", vm?.CanStage == true);
        Workbench.Context.Set("diffCanUnstage", vm?.CanUnstage == true);
    }

    /// <summary>Runs a diff command that takes time on the active diff document's view.</summary>
    public Task OnDiffAsync(Func<DiffView, Task> action) =>
        Layout.ActiveDocument is DiffDocument { View: { } view } ? action(view) : Task.CompletedTask;

    /// <summary>The editor's change peek (ADR 0008): the file's working-tree diff, set up as a diff document's, with Undo for Discard.</summary>
    DiffViewModel? IEditorServices.NewChangePeekDiff(string path)
    {
        if (Git.RepositoryFor(path) is null)
        {
            return null;
        }

        var viewModel = new DiffViewModel(Git.ServiceFor(path), path, staged: false) { UndoesInBuffer = true };
        ConfigureDiff(viewModel);
        return viewModel;
    }

    /// <summary>The change peek's Open: the file's working-tree diff as a document.</summary>
    Task IEditorServices.OpenWorkingTreeDiffAsync(string path) => OpenDiffAsync(path, staged: false);

    /// <summary>A diff document for a view model: the shell's services, the layout from the settings, shortcuts and opening files.</summary>
    private DiffDocument NewDiffDocument(DiffViewModel viewModel)
    {
        ConfigureDiff(viewModel);
        return new DiffDocument(viewModel, EditorFont, DiffServices);
    }

    /// <summary>A diff's saved layout and staging controls, its shortcuts, and where Open File and the staged side go.</summary>
    private void ConfigureDiff(DiffViewModel viewModel)
    {
        viewModel.LoadLayout(Workbench.Settings.GetString(BuiltIns.DiffLayoutSetting, DiffViewModel.LayoutSideBySide));
        viewModel.SaveLayout = vm => _ = SaveDiffLayoutAsync(vm);
        viewModel.ShortcutFor = command => Workbench.Keybindings.GetBinding(command)?.ToLabel(Workbench.Platform);
        viewModel.OpenFile = (path, line) => OpenFileAsync(path, at: new Position(line - 1, 0));
        viewModel.OpenStaged = path => OpenDiffAsync(path, staged: true);
        viewModel.LoadStagingControls(Workbench.Settings.GetBoolean(BuiltIns.DiffStagingControlsSetting, false));
        viewModel.SaveStagingControls = vm => _ = SaveDiffSettingAsync(BuiltIns.DiffStagingControlsSetting, vm.ShowStagingControls);
        viewModel.Services ??= DiffServices;
    }

    private Task SaveDiffLayoutAsync(DiffViewModel viewModel) =>
        SaveDiffSettingAsync(BuiltIns.DiffLayoutSetting, () => Workbench.Settings.SetAsync(BuiltIns.DiffLayoutSetting, viewModel.Layout, SettingScope.User, CancellationToken.None));

    private Task SaveDiffSettingAsync(string key, bool value) =>
        SaveDiffSettingAsync(key, () => Workbench.Settings.SetAsync(key, value, SettingScope.User, CancellationToken.None));

    private async Task SaveDiffSettingAsync(string key, Func<Task> save)
    {
        try
        {
            await save().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Workbench.Log.AppendLine($"[diff] {key} wasn't saved: {ex.Message}");
        }
    }

    /// <summary>Runs a diff command on the active diff document's view.</summary>
    public Task OnDiff(Action<DiffView> action)
    {
        if (Layout.ActiveDocument is DiffDocument { View: { } view })
        {
            action(view);
        }

        return Task.CompletedTask;
    }

    /// <summary>Runs a diff command on the active diff document's view model (it needs no view).</summary>
    public Task OnDiffDocument(Action<DiffViewModel> action)
    {
        if (Layout.ActiveDocument is DiffDocument document)
        {
            action(document.ViewModel);
        }

        return Task.CompletedTask;
    }

    private CodeDocument? OpenDocumentOf(string path) =>
        _models.TryGetValue(Path.GetFullPath(path), out var model) && !model.IsReadOnly ? model : null;

    /// <summary>
    /// The language service's semantic tokens for the whole open document of <paramref name="path"/> while its text is
    /// <paramref name="text"/> (the side of a diff that is the open document), in the shell's legend; null otherwise.
    /// </summary>
    private async Task<int[]?> SemanticTokensForAsync(string path, string text, CancellationToken cancellationToken) =>
        await SemanticTokensForAsync(path, text, null, cancellationToken).ConfigureAwait(true);

    private async Task<int[]?> SemanticTokensForAsync(string path, string text, (int Start, int End)? lines, CancellationToken cancellationToken)
    {
        // The lengths first: the open document's text is made a string for the comparison.
        if (OpenDocumentOf(path) is not { } model || model.Text.TextLength != text.Length || model.Text.Text != text
            || ((IEditorServices)this).Client(model) is not { Capabilities.SemanticTokensProvider: { } provider } client)
        {
            return null;
        }

        var version = model.Version;
        var range = !provider.Range ? null
            : lines is { } window ? new LanguageServices.Protocol.Range(new Position(Math.Max(0, window.Start), 0), new Position(Math.Min(model.Text.LineCount, window.End), 0))
            : new LanguageServices.Protocol.Range(new Position(0, 0), new Position(model.Text.LineCount, 0));
        var tokens = await client.SemanticTokensAsync(model.Uri, range, cancellationToken).ConfigureAwait(true);
        if (tokens.ResultId == CodeEditorController.SyntacticResult)
        {
            tokens = await client.SemanticTokensAsync(model.Uri, range, cancellationToken).ConfigureAwait(true); // the full answer, waited for
        }

        return version == model.Version ? SemanticColorizer.Remap(tokens.Data, provider.Legend.TokenTypes) : null;
    }
}
