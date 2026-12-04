using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Files read-only on disk (plugin API 1.6.0): a source control's file that isn't checked out (TFVC's server workspaces),
/// a file checked in read-only, or one the user may not write. The first edit asks the file's source control to make it
/// writable while typing goes on; until it is, the editor's bar says so and offers Make Writable. Saving asks the source
/// control again, then the user: Overwrite, Save As… or Cancel.
/// </summary>
public sealed partial class ShellHost
{
    private readonly List<CodeDocument> _readOnlyEdits = [];
    private readonly Dictionary<string, Task> _preparingEdits = new(StringComparer.Ordinal);

    /// <summary>A read-only file was edited: asked about with the others edited in the same turn (a rename across files).</summary>
    private void OnEditedWhileFileReadOnly(CodeDocument model)
    {
        if (Plugins.SourceControlFor(model.Path) is null || _readOnlyEdits.Contains(model))
        {
            return;
        }

        model.IsPreparingEdit = true;
        _readOnlyEdits.Add(model);
        if (_readOnlyEdits.Count == 1)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(PrepareReadOnlyEdits, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    private void PrepareReadOnlyEdits()
    {
        var edited = _readOnlyEdits.ToList();
        _readOnlyEdits.Clear();
        foreach (var group in edited.GroupBy(m => Plugins.SourceControlFor(m.Path)?.Id))
        {
            var models = group.ToList();
            var task = PrepareEditAsync(group.Key, models);
            foreach (var model in models)
            {
                _preparingEdits[model.Path] = task;
            }
        }
    }

    private async Task PrepareEditAsync(string? providerId, List<CodeDocument> models)
    {
        try
        {
            if (providerId is not null)
            {
                var answer = await Plugins.PrepareSourceControlEditAsync(providerId, [.. models.Select(m => m.Path)], CancellationToken.None).ConfigureAwait(true);
                Workbench.Log.AppendLine($"[read-only] {providerId} answered {answer} for {models.Count} file(s) edited");
            }
        }
        finally
        {
            foreach (var model in models)
            {
                model.RefreshFileReadOnly();
                model.IsPreparingEdit = false;
                _preparingEdits.Remove(model.Path);
            }
        }
    }

    /// <summary>
    /// Before saving <paramref name="models"/>: the ones whose files are read-only go to their source control, then to the
    /// user. Returns the ones to save now; the others were cancelled, or saved somewhere else (Save As…).
    /// </summary>
    private async Task<IReadOnlyList<CodeDocument>> PrepareReadOnlySavesAsync(IReadOnlyList<CodeDocument> models)
    {
        foreach (var model in models)
        {
            if (_preparingEdits.TryGetValue(model.Path, out var preparing))
            {
                await preparing.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            }

            model.RefreshFileReadOnly();
        }

        var readOnly = models.Where(m => m.IsFileReadOnly).ToList();
        if (readOnly.Count == 0)
        {
            return models;
        }

        var skipped = new HashSet<CodeDocument>();
        foreach (var group in readOnly.GroupBy(m => Plugins.SourceControlFor(m.Path)?.Id).Where(g => g.Key is not null))
        {
            var answer = await Plugins.PrepareSourceControlSaveAsync(group.Key!, [.. group.Select(m => m.Path)], CancellationToken.None).ConfigureAwait(true);
            Workbench.Log.AppendLine($"[read-only] {group.Key} answered {answer} for {group.Count()} file(s) saved");
            foreach (var model in group)
            {
                model.RefreshFileReadOnly();
                if (answer == "cancel")
                {
                    skipped.Add(model);
                }
                else if (answer == "saveAs")
                {
                    skipped.Add(model);
                    await SaveAsAsync(model).ConfigureAwait(true);
                }
            }
        }

        // What's still read-only is the user's to decide, one file at a time.
        foreach (var model in readOnly.Where(m => m.IsFileReadOnly && !skipped.Contains(m)))
        {
            var overwrite = Localizer.Get("msg.readOnlyFiles.overwrite", "Overwrite");
            var saveAs = Localizer.Get("msg.readOnlyFiles.saveAs", "Save As…");
            var cancel = Localizer.Get("msg.readOnlyFiles.cancel", "Cancel");
            var choice = (await Dialogs.ShowAsync(new DialogRequest(
                Localizer.Get("msg.readOnlyFiles.saveOfReadOnlyFile", "Save of Read-Only File"),
                Localizer.Format("msg.readOnlyFiles.isReadOnly", "{0} is read-only. Overwrite it, or save your changes as another file?", model.Name),
                [overwrite, saveAs, cancel])
            {
                DefaultButton = saveAs,
                Icon = "lock",
                Context = model.Path,
            }).ConfigureAwait(true)).Button;
            if (choice == overwrite)
            {
                try
                {
                    model.MakeWritable();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Workbench.Notifications.Error(Localizer.Format("msg.readOnlyFiles.couldNotMakeWritable", "Could not make {0} writable: {1}", model.Path, ex.Message));
                    skipped.Add(model);
                }
            }
            else
            {
                skipped.Add(model);
                if (choice == saveAs)
                {
                    await SaveAsAsync(model).ConfigureAwait(true);
                }
            }
        }

        return [.. models.Where(m => !skipped.Contains(m))];
    }

    /// <summary>
    /// Save As… for a read-only file: writes the document's text to the file the user picks and opens it there; the
    /// read-only file closes unchanged.
    /// </summary>
    private async Task<bool> SaveAsAsync(CodeDocument model)
    {
        if (Window is not { } window)
        {
            return false;
        }

        var extension = System.IO.Path.GetExtension(model.Path);
        var target = await window.SaveFileAsync(
            Localizer.Get("msg.readOnlyFiles.saveFileAs", "Save File As"),
            model.Name,
            extension.Length > 0 ? Localizer.Format("msg.readOnlyFiles.filesOfType", "{0} files", extension) : Localizer.Get("msg.readOnlyFiles.allFiles", "All files"),
            [extension.Length > 0 ? "*" + extension : "*"]).ConfigureAwait(true);
        if (target is null || string.Equals(System.IO.Path.GetFullPath(target), System.IO.Path.GetFullPath(model.Path), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            await TextFiles.WriteAsync(target, model.Text.Text, model.Format, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Workbench.Notifications.Error(Localizer.Format("msg.editor.couldNotSave", "Could not save {0}: {1}", target, ex.Message));
            return false;
        }

        var views = Layout.Documents.OfType<CodeEditorDocument>().Where(d => d.Model == model).ToList<Docking.ShellDocument>();
        await OpenFileAsync(target, preview: false).ConfigureAwait(true);
        Layout.CloseDocuments(views.Where(d => d.Owner is not null));
        StatusBar.ShowMessage(Localizer.Format("msg.editor.saved", "Saved {0}", System.IO.Path.GetFileName(target)), TimeSpan.FromSeconds(3));
        return true;
    }
}
