using Codalus.Shell.Editor;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Bookmarks;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>Bookmarks (M12b): toggle, next and previous across files, rename, clear, and the Bookmarks window.</summary>
public sealed partial class ShellHost
{
    public BookmarkService Bookmarks { get; private set; } = null!;

    public BookmarksViewModel BookmarkList { get; private set; } = null!;

    BookmarkService IEditorServices.Bookmarks => Bookmarks;

    public const string TaskListTokensSetting = "taskList.tokens";

    public TaskListViewModel TaskList { get; private set; } = null!;

    private void InitializeBookmarks()
    {
        TaskList = new TaskListViewModel(cancellationToken => GatherAsync(SearchableFiles(), null, mustExist: true, cancellationToken), () =>
        {
            var tokens = Workbench.Settings.GetStrings(TaskListTokensSetting);
            return tokens.Count > 0 ? tokens : ["TODO", "HACK", "UNDONE"];
        }, (path, position) => OpenFileAsync(path, preview: false, position));
        Bookmarks = new BookmarkService(Path.Combine(Workbench.Paths.State, "bookmarks.json"));
        BookmarkList = new BookmarksViewModel(Bookmarks, b => _ = GoToBookmarkAsync(b), RenameBookmarkAsync);
    }

    /// <summary>Ctrl+K Ctrl+K: a bookmark on the caret's line, or none.</summary>
    public void ToggleBookmark()
    {
        if (ActiveEditor is { Controller: { } controller } editor && !editor.Model.IsReadOnly)
        {
            var added = Bookmarks.Toggle(editor.Model.Path, controller.Caret.Line);
            StatusBar.ShowMessage(added ? Localizer.Format("msg.bookmarks.addedOnLine", "Bookmark added on line {0}.", controller.Caret.Line) : Localizer.Get("msg.bookmarks.removed", "Bookmark removed."), TimeSpan.FromSeconds(2));
        }
    }

    /// <summary>Ctrl+K Ctrl+N / Ctrl+K Ctrl+P: the next or previous bookmark, across files.</summary>
    public async Task NextBookmarkAsync(int direction)
    {
        var path = ActiveEditor?.Model.Path;
        var line = ActiveEditor?.Controller?.Caret.Line ?? 0;
        if (Bookmarks.Next(path, line, direction) is not { } bookmark)
        {
            ShowMessage(Localizer.Get("msg.bookmarks.none", "There are no bookmarks."));
            return;
        }

        await GoToBookmarkAsync(bookmark).ConfigureAwait(true);
    }

    private async Task GoToBookmarkAsync(Bookmark bookmark)
    {
        RememberLocation();
        await OpenFileAsync(bookmark.Path, preview: false, new LanguageServices.Protocol.Position(bookmark.Line - 1, 0)).ConfigureAwait(true);
    }

    private async Task RenameBookmarkAsync(Bookmark bookmark)
    {
        var rename = Localizer.Get("msg.bookmarks.rename", "Rename");
        var choice = await Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.bookmarks.renameBookmark", "Rename Bookmark"),
            Localizer.Format("msg.bookmarks.nameForTheBookmarkAt", "Name for the bookmark at {0}:{1}:", Path.GetFileName(bookmark.Path), bookmark.Line),
            [rename, Localizer.Get("msg.bookmarks.cancel", "Cancel")])
        {
            Input = bookmark.Name ?? string.Empty,
        }).ConfigureAwait(true);
        if (choice.Button == rename)
        {
            Bookmarks.Rename(bookmark, choice.Input);
        }
    }
}
