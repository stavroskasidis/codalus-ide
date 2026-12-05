using System.Globalization;
using Codalus.Shell.Editor;
using Codalus.Shell.Editor.IntelliSense;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Commands;
using Codalus.Workbench.Context;
using Codalus.Workbench.Menus;
using Codalus.Workbench.Settings;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>Editor settings, commands, key bindings and menus (ADR 0005).</summary>
internal static partial class BuiltIns
{
    /// <summary>Editor key bindings; they apply while an editor has focus (<c>editorTextFocus</c>).</summary>
    public const string EditorKeybindings = """
        [
          { "key": "ctrl+j", "command": "editor.action.triggerSuggest", "when": "editorTextFocus" },
          { "key": "ctrl+space", "command": "editor.action.triggerSuggest", "when": "editorTextFocus" },
          { "mac": "alt+escape", "command": "editor.action.triggerSuggest", "when": "editorTextFocus" },
          { "key": "ctrl+shift+space", "command": "editor.action.triggerParameterHints", "when": "editorTextFocus" },
          { "key": "primary+k primary+i", "command": "editor.action.showHover", "when": "editorTextFocus" },
          { "key": "f12", "command": "editor.action.revealDefinition", "when": "editorTextFocus" },
          { "key": "primary+f12", "command": "editor.action.goToImplementation", "when": "editorTextFocus" },
          { "key": "primary+m primary+m", "mac": "cmd+alt+[", "command": "editor.action.toggleFold", "when": "editorTextFocus" },
          { "key": "primary+m primary+o", "mac": "cmd+k cmd+0", "command": "editor.action.foldAll", "when": "editorTextFocus" },
          { "key": "primary+m primary+l", "mac": "cmd+k cmd+o", "command": "editor.action.toggleAllFolds", "when": "editorTextFocus" },
          { "key": "primary+m primary+x", "mac": "cmd+k cmd+j", "command": "editor.action.unfoldAll", "when": "editorTextFocus" },
          { "key": "primary+f", "command": "editor.action.find", "when": "editorTextFocus" },
          { "key": "primary+h", "mac": "cmd+alt+f", "command": "editor.action.replace", "when": "editorTextFocus" },
          { "key": "f3", "command": "editor.action.findNext", "when": "editorTextFocus" },
          { "key": "shift+f3", "command": "editor.action.findPrevious", "when": "editorTextFocus" },
          { "key": "primary+g", "mac": "ctrl+g", "command": "editor.action.gotoLine", "when": "editorTextFocus" },
          { "key": "ctrl+alt+up", "linux": "shift+alt+up", "command": "editor.action.insertCursorAbove", "when": "editorTextFocus" },
          { "key": "ctrl+alt+down", "linux": "shift+alt+down", "command": "editor.action.insertCursorBelow", "when": "editorTextFocus" },
          { "key": "shift+alt+.", "command": "editor.action.addSelectionToNextFindMatch", "when": "editorTextFocus" },
          { "key": "shift+alt+;", "command": "editor.action.selectHighlights", "when": "editorTextFocus" },
          { "key": "primary+k primary+b", "command": "snippets.manager" },
          { "key": "primary+shift+s", "command": "file.saveAll" },
          { "key": "ctrl+-", "mac": "ctrl+-", "command": "workbench.navigateBack" },
          { "key": "ctrl+shift+-", "mac": "ctrl+shift+-", "command": "workbench.navigateForward" },
          { "key": "ctrl+tab", "command": "workbench.switchDocument", "when": "activeDocumentKind" },
          { "key": "ctrl+shift+tab", "command": "workbench.switchDocumentBack", "when": "activeDocumentKind" },
          { "key": "ctrl+alt+pagedown", "command": "workbench.nextDocument", "when": "activeDocumentKind" },
          { "key": "ctrl+alt+pageup", "command": "workbench.previousDocument", "when": "activeDocumentKind" },
          { "key": "primary+\\", "command": "workbench.splitEditorRight", "when": "activeDocumentKind == textFile && keyboardScheme == vscode" },
          { "key": "primary+k primary+\\", "command": "workbench.splitEditorDown", "when": "activeDocumentKind == textFile" },
          { "key": "primary+\\ primary+e", "command": "workbench.view.errorList", "when": "keyboardScheme != vscode" },
          { "key": "shift+f12", "command": "editor.action.referenceSearch", "when": "editorTextFocus" },
          { "key": "f2", "command": "editor.action.rename", "when": "editorTextFocus" },
          { "key": "primary+r primary+r", "command": "editor.action.rename", "when": "editorTextFocus" },
          { "key": "primary+.", "command": "editor.action.quickFix", "when": "editorTextFocus" },
          { "key": "alt+enter", "command": "editor.action.quickFix", "when": "editorTextFocus" },
          { "key": "alt+.", "command": "editor.action.applyTopFix", "when": "editorTextFocus" },
          { "key": "alt+n", "command": "editor.action.completionFilter.namespaces", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+c", "command": "editor.action.completionFilter.classes", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+s", "command": "editor.action.completionFilter.structures", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+i", "command": "editor.action.completionFilter.interfaces", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+e", "command": "editor.action.completionFilter.enums", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+d", "command": "editor.action.completionFilter.delegates", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+o", "command": "editor.action.completionFilter.constants", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+f", "command": "editor.action.completionFilter.fields", "when": "editorTextFocus && suggestWidgetVisible && keyboardScheme != emacs" },
          { "key": "alt+v", "command": "editor.action.completionFilter.events", "when": "editorTextFocus && suggestWidgetVisible && keyboardScheme != emacs" },
          { "key": "alt+p", "command": "editor.action.completionFilter.properties", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+m", "command": "editor.action.completionFilter.methods", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+x", "command": "editor.action.completionFilter.extensionMethods", "when": "editorTextFocus && suggestWidgetVisible && keyboardScheme != emacs" },
          { "key": "alt+l", "command": "editor.action.completionFilter.locals", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+k", "command": "editor.action.completionFilter.keywords", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+t", "command": "editor.action.completionFilter.snippets", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "alt+j", "command": "editor.action.completionFilter.targetType", "when": "editorTextFocus && suggestWidgetVisible" },
          { "key": "primary+k primary+d", "command": "editor.action.formatDocument", "when": "editorTextFocus" },
          { "key": "primary+k primary+c", "command": "editor.action.addCommentLine", "when": "editorTextFocus" },
          { "key": "primary+k v", "command": "markdown.showPreviewToSide", "when": "activeDocumentKind == textFile" },
          { "key": "primary+k primary+v", "command": "markdown.togglePreview", "when": "activeDocumentKind == textFile" },
          { "key": "primary+k primary+u", "command": "editor.action.removeCommentLine", "when": "editorTextFocus" },
          { "key": "primary+/", "command": "editor.action.commentLine", "when": "editorTextFocus" },
          { "key": "primary+alt+space", "mac": "ctrl+.", "command": "editor.action.triggerWordCompletion", "when": "editorTextFocus" },
          { "key": "shift+alt+f", "command": "editor.action.formatDocument", "when": "editorTextFocus" },
          { "key": "primary+k primary+f", "command": "editor.action.formatSelection", "when": "editorTextFocus" },
          { "key": "primary+t", "command": "workbench.action.gotoAll" },
          { "key": "alt+home", "command": "editor.action.goToBase", "when": "editorTextFocus" },
          { "key": "primary+k primary+x", "command": "editor.action.insertSnippet", "when": "editorTextFocus" },
          { "key": "primary+d", "command": "editor.action.duplicateSelection", "when": "editorTextFocus" },
          { "key": "primary+k primary+e", "command": "editor.action.codeCleanup", "when": "editorTextFocus" },
          { "key": "primary+k primary+k", "command": "bookmarks.toggle", "when": "editorTextFocus" },
          { "key": "primary+k primary+n", "command": "bookmarks.next" },
          { "key": "primary+k primary+p", "command": "bookmarks.previous" },
          { "key": "primary+k primary+l", "command": "bookmarks.clearAll" },
          { "key": "alt+up", "command": "editor.action.moveLinesUpAction", "when": "editorTextFocus" },
          { "key": "alt+down", "command": "editor.action.moveLinesDownAction", "when": "editorTextFocus" },
          { "key": "shift+alt+=", "command": "editor.action.smartSelect.expand", "when": "editorTextFocus" },
          { "key": "shift+alt+-", "command": "editor.action.smartSelect.shrink", "when": "editorTextFocus" },
          { "key": "primary+shift+v", "command": "editor.action.pasteFromClipboardRing", "when": "editorTextFocus" },
          { "key": "primary+shift+.", "command": "editor.action.fontZoomIn", "when": "editorTextFocus" },
          { "key": "primary+shift+,", "command": "editor.action.fontZoomOut", "when": "editorTextFocus" },
          { "key": "primary+k primary+shift+s", "command": "editor.action.surroundWithSnippet", "when": "editorTextFocus" },
          { "key": "alt+f12", "command": "editor.action.peekDefinition", "when": "editorTextFocus" },
          { "key": "shift+alt+h", "command": "editor.action.showCallHierarchy", "when": "editorTextFocus" },
          { "key": "shift+f1", "command": "editor.action.showHelp", "when": "editorTextFocus" },
          { "key": "f8", "command": "editor.action.marker.next", "when": "editorTextFocus" },
          { "key": "shift+f8", "command": "editor.action.marker.prev", "when": "editorTextFocus" },
          { "key": "primary+shift+backspace", "command": "workbench.action.navigateToLastEditLocation" },
          { "key": "primary+shift+f", "command": "workbench.action.findInFiles" },
          { "key": "primary+shift+h", "command": "workbench.action.replaceInFiles" }
        ]
        """;

    /// <summary>
    /// Bracket pair colors, whose default follows the theme's family (D47): off in Classic, as the classic IDE has none, and
    /// on in the families. The shell registers it again with the active family's default when the family changes; a
    /// value in settings.json wins either way.
    /// </summary>
    public static SettingDescriptor BracketPairColorizationSetting(string family) =>
        SettingDescriptor.Create(EditorOptions.BracketPairColorizationKey, family == Theming.ThemeService.Classic ? "false" : "true", SettingType.Boolean, ContributionSource.Shell) with
        {
            Title = "Bracket Pair Colorization",
            Category = "Text Editor",
            Description = "Color matching brackets by nesting depth. By default it's off in the Classic themes and on in the others.",
            Order = 19,
        };

    public static IReadOnlyList<SettingDescriptor> EditorSettings()
    {
        var shell = ContributionSource.Shell;
        SettingDescriptor Setting(string key, string json, SettingType type, string title, string description, int order) =>
            SettingDescriptor.Create(key, json, type, shell) with { Title = title, Category = "Text Editor", Description = description, Order = order };
        return
        [
            Setting(EditorOptions.TabSizeKey, "4", SettingType.Integer, "Tab Size", "Columns per indentation level. An .editorconfig file overrides it.", 3) with { Minimum = 1, Maximum = 16 },
            Setting(EditorOptions.InsertSpacesKey, "true", SettingType.Boolean, "Insert Spaces", "Indent with spaces instead of tabs. An .editorconfig file overrides it.", 4),
            Setting(EditorOptions.WordWrapKey, "false", SettingType.Boolean, "Word Wrap", "Wrap long lines in the editor.", 5),
            Setting(EditorOptions.MinimapKey, "true", SettingType.Boolean, "Minimap", "Show a miniature of the document beside the editor.", 6),
            Setting(EditorOptions.LineNumbersKey, "true", SettingType.Boolean, "Line Numbers", "Show line numbers.", 7),
            Setting(EditorOptions.RenderWhitespaceKey, "\"none\"", SettingType.String, "Render Whitespace", "Show spaces and tabs.", 8) with { Enum = ["none", "all"], EnumDescriptions = ["Hidden", "Visible"] },
            Setting(EditorOptions.RulersKey, "[]", SettingType.StringArray, "Rulers", "Columns at which to draw vertical rulers, e.g. 120.", 9),
            Setting(EditorOptions.HighlightCurrentLineKey, "true", SettingType.Boolean, "Highlight Current Line", "Highlight the line with the caret.", 10),
            Setting(EditorOptions.FormatOnTypeKey, "true", SettingType.Boolean, "Format on Type", "Format the statement or block after typing ; or }.", 11),
            Setting(EditorOptions.CommitOnSpaceKey, "true", SettingType.Boolean, "Completion: Commit on Space", "Typing a space commits the completion list's selected item, as ( . ; and the other commit characters do. Off: Space just types a space.", 11),
            SettingDescriptor.Create(ShellHost.XmlSchemasSetting, "{}", SettingType.Object, ContributionSource.Shell) with
            {
                Title = "XML Schemas",
                Category = "XML",
                Description = "XSD schemas that validate XML files, by a glob over their paths: { \"**/*.config\": \"schemas/config.xsd\" }. Relative schema paths are from the solution's folder. Files can also name their schemas with xsi:schemaLocation or xsi:noNamespaceSchemaLocation. Schemas are never downloaded.",
            },
            SettingDescriptor.Create(ShellHost.SchemaDownloadSetting, "true", SettingType.Boolean, ContributionSource.Shell) with
            {
                Title = "Download JSON Schemas",
                Category = "JSON",
                Description = "Download schemas from SchemaStore.org (cached for a week) for JSON and YAML files without a bundled schema. Takes effect after a restart.",
            },
            Setting(EditorOptions.AutoClosingBracketsKey, "true", SettingType.Boolean, "Auto Closing Brackets", "Insert the closing bracket or quote after typing an opening one, as the language defines them.", 12),
            Setting(EditorOptions.InlayParameterNamesKey, "true", SettingType.Boolean, "Inlay Hints: Parameter Names", "Show parameter names before literal and new arguments.", 13),
            Setting(EditorOptions.InlayTypesKey, "false", SettingType.Boolean, "Inlay Hints: Types", "Show the inferred types of var declarations and lambda parameters.", 14),
            Setting(EditorOptions.CodeLensKey, "true", SettingType.Boolean, "CodeLens", "Show reference and implementation counts at the end of declarations.", 15),
            Setting(EditorOptions.GitCodeLensKey, "true", SettingType.Boolean, "CodeLens: Git History", "Show each member's last author and when, and its numbers of authors and changes, from Git blame (files in a repository).", 15),
            Setting(EditorOptions.TestCodeLensKey, "true", SettingType.Boolean, "CodeLens: Test Status", "Show each test's last outcome, and how many of a test class's tests pass.", 15),
            Setting(EditorOptions.InlineDiagnosticsKey, "false", SettingType.Boolean, "Inline Diagnostics", "Show error and warning messages at the end of their line.", 16),
            Setting(EditorOptions.InheritanceMarginKey, "true", SettingType.Boolean, "Inheritance Margin", "Show glyphs for members that implement, override or are overridden, with navigation.", 17),
            Setting(EditorOptions.IndentGuidesKey, "true", SettingType.Boolean, "Indentation Guides", "Draw vertical lines at indentation levels.", 18),
            BracketPairColorizationSetting(Theming.ThemeService.Classic),
            Setting(EditorOptions.StickyScrollKey, "true", SettingType.Boolean, "Sticky Scroll", "Keep the headers of the enclosing scopes at the top of the editor while scrolling.", 20),
            Setting(EditorOptions.OverviewRulerKey, "true", SettingType.Boolean, "Overview Ruler", "Mark errors, warnings, changes, breakpoints, find results and the caret beside the scroll bar.", 21),
            Setting(EditorOptions.NavigationBarKey, "true", SettingType.Boolean, "Navigation Bar", "Show the type and member drop-downs above the editor.", 22),
            Setting(ShellHost.FormatOnSaveSetting, "false", SettingType.Boolean, "Format on Save", "Format the document with its language service before saving.", 23),
            Setting(ShellHost.PasteAddsImportsSetting, "true", SettingType.Boolean, "Add Missing Usings on Paste", "Add the usings (Imports) that pasted C# or Visual Basic code needs, when the namespace is unambiguous or the one it was copied under.", 24),
            SettingDescriptor.Create(ShellHost.CodeCleanupFixesSetting, "[]", SettingType.StringArray, shell) with
            {
                Title = "Code Cleanup Fixes",
                Category = "Code Cleanup",
                Description = "Diagnostic ids whose fixes Code Cleanup applies (empty: unused usings, simplified names, braces, accessibility modifiers, readonly fields, new(), file-scoped namespaces). Then it sorts usings and formats.",
            },
            SettingDescriptor.Create(ShellHost.CodeCleanupOnSaveSetting, "false", SettingType.Boolean, shell) with
            {
                Title = "Run Code Cleanup on Save",
                Category = "Code Cleanup",
                Description = "Run Code Cleanup on C# files before they are saved.",
            },
            SettingDescriptor.Create(ShellHost.TaskListTokensSetting, "[\"TODO\", \"HACK\", \"UNDONE\"]", SettingType.StringArray, shell) with
            {
                Title = "Task List Tokens",
                Category = "Task List",
                Description = "Comment tokens the Task List collects (a comment starting with one of them).",
            },
            SettingDescriptor.Create(ShellHost.AutoRecoverSetting, "true", SettingType.Boolean, shell) with
            {
                Title = "AutoRecover",
                Category = "Files",
                Description = "Back up unsaved changes every 30 seconds and offer to restore them after a crash.",
            },
            SettingDescriptor.Create("navigation.sourceLink", "false", SettingType.Boolean, shell) with
            {
                Title = "Source Link",
                Category = "Navigation",
                Description = "Download the original source of library code from its Source Link URL (GitHub and the like) on Go to Definition. Embedded sources are always used; otherwise the code is decompiled.",
            },
            SettingDescriptor.Create("languageServices.analysisScope", "\"openDocuments\"", SettingType.String, shell) with
            {
                Title = "Background Analysis Scope",
                Category = "Language Services",
                Description = "Where analyzers run in the background. Compiler errors are always reported for the whole solution. The current project is the active document's, or the startup project.",
                Enum = ["openDocuments", "currentProject", "solution"],
                EnumDescriptions = ["Open documents", "Current project", "Entire solution"],
            },
            SettingDescriptor.Create(ViewModels.SolutionExplorerViewModel.ShowMembersSetting, "true", SettingType.Boolean, shell) with
            {
                Title = "Show Members Under Files",
                Category = "Solution Explorer",
                Description = "C# and Visual Basic files expand into the types and members they declare; choosing one goes to it.",
            },
            SettingDescriptor.Create(ViewModels.SolutionExplorerViewModel.TrackActiveItemSetting, "false", SettingType.Boolean, shell) with
            {
                Title = "Track Active Item",
                Category = "Solution Explorer",
                Description = "Selects the active document in Solution Explorer as you switch documents, as Sync with Active Document does.",
            },
            SettingDescriptor.Create("errorList.groupBy", "\"none\"", SettingType.String, shell) with
            {
                Title = "Group By",
                Category = "Error List",
                Description = "How the Error List groups its diagnostics. Groups collapse with a click.",
                Enum = ["none", "project", "file", "severity", "code", "source"],
                EnumDescriptions = ["No grouping", "Project", "File", "Severity", "Code", "Source (build or IntelliSense)"],
            },
            SettingDescriptor.Create(ViewModels.ReferencesViewModel.GroupBySetting, "\"projectThenDefinition\"", SettingType.String, shell) with
            {
                Title = "Group By",
                Category = "Find All References",
                Description = "How the References window groups the references. Its Group by box changes it too; List View shows them without groups.",
                Enum = [.. ViewModels.ReferencesGrouping.Ids],
                EnumDescriptions = [.. ViewModels.ReferencesGrouping.All],
            },
            SettingDescriptor.Create(ViewModels.ReferencesViewModel.ColumnWidthsSetting, "\"\"", SettingType.String, shell) with
            {
                Title = "Column Widths",
                Category = "Find All References",
                Description = "The widths of the References window's columns in pixels, from File to Kind (Code takes the rest), as its column splitters leave them. Empty: the default widths.",
            },
        ];
    }

    public static void RegisterEditorCommands(ShellHost shell)
    {
        var commands = shell.Workbench.Commands;
        void Add(string id, string title, string category, CommandHandler handler, string? enablement = null, bool palette = true) =>
            commands.Register(
                new CommandDescriptor(id, title, ContributionSource.Shell)
                {
                    Category = category,
                    Enablement = WhenClause.Parse(enablement),
                    ShowInPalette = palette,
                },
                handler);

        CommandHandler OnEditor(Action<CodeEditorController> action) => Ui(() =>
        {
            if (shell.ActiveEditor?.Controller is { } controller)
            {
                action(controller);
            }
        });

        CommandHandler OnEditorAsync(Func<CodeEditorController, Task> action) => Ui(() =>
            shell.ActiveEditor?.Controller is { } controller ? action(controller) : Task.CompletedTask);

        // A diff side the user types in is an editor too (ADR 0008): its commands act on the pane the caret is in.
        const string Editor = "activeDocumentKind == textFile || diffEditorFocus";
        Add("editor.action.triggerSuggest", "Trigger Suggest", "Editor", OnEditor(c => c.ShowCompletion()), Editor);
        Add("editor.action.triggerParameterHints", "Parameter Info", "Editor", OnEditor(c => c.ShowSignatureHelp()), Editor);
        Add("editor.action.showHover", "Quick Info", "Editor", OnEditor(c => c.ShowQuickInfoAtCaret()), Editor);
        Add("editor.action.applyTopFix", "Apply Top Fix", "Editor", Ui(shell.ApplyTopFixAtCaretAsync), Editor);

        // The completion list's filters: Alt and a letter while the list is open, as a classic IDE binds them.
        Add(SymbolKinds.FilterCommandPrefix + "namespaces", "Completion List: Toggle Namespaces", "Editor", OnEditor(c => c.ToggleCompletionFilter("namespaces")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "classes", "Completion List: Toggle Classes", "Editor", OnEditor(c => c.ToggleCompletionFilter("classes")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "structures", "Completion List: Toggle Structures", "Editor", OnEditor(c => c.ToggleCompletionFilter("structures")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "interfaces", "Completion List: Toggle Interfaces", "Editor", OnEditor(c => c.ToggleCompletionFilter("interfaces")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "enums", "Completion List: Toggle Enums", "Editor", OnEditor(c => c.ToggleCompletionFilter("enums")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "delegates", "Completion List: Toggle Delegates", "Editor", OnEditor(c => c.ToggleCompletionFilter("delegates")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "constants", "Completion List: Toggle Constants", "Editor", OnEditor(c => c.ToggleCompletionFilter("constants")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "fields", "Completion List: Toggle Fields", "Editor", OnEditor(c => c.ToggleCompletionFilter("fields")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "events", "Completion List: Toggle Events", "Editor", OnEditor(c => c.ToggleCompletionFilter("events")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "properties", "Completion List: Toggle Properties", "Editor", OnEditor(c => c.ToggleCompletionFilter("properties")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "methods", "Completion List: Toggle Methods", "Editor", OnEditor(c => c.ToggleCompletionFilter("methods")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "extensionMethods", "Completion List: Toggle Extension Methods", "Editor", OnEditor(c => c.ToggleCompletionFilter("extensionMethods")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "locals", "Completion List: Toggle Locals and Parameters", "Editor", OnEditor(c => c.ToggleCompletionFilter("locals")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "keywords", "Completion List: Toggle Keywords", "Editor", OnEditor(c => c.ToggleCompletionFilter("keywords")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + "snippets", "Completion List: Toggle Snippets", "Editor", OnEditor(c => c.ToggleCompletionFilter("snippets")), "suggestWidgetVisible", palette: false);
        Add(SymbolKinds.FilterCommandPrefix + SymbolKinds.TargetTypeFilter, "Completion List: Toggle Target Type Matches", "Editor", OnEditor(c => c.ToggleCompletionFilter(SymbolKinds.TargetTypeFilter)), "suggestWidgetVisible", palette: false);
        Add("editor.action.revealDefinition", "Go to Definition", "Editor", OnEditorAsync(c => c.GoToDefinitionAsync()), Editor);
        Add("editor.action.goToImplementation", "Go to Implementation", "Editor", OnEditorAsync(c => c.GoToImplementationAsync()), Editor);
        Add("editor.action.goToDerived", "Go to Derived Types", "Editor", OnEditorAsync(c => c.GoToImplementationAsync()), Editor);
        Add("editor.action.goToBase", "Go to Base", "Editor", Ui(shell.GoToBaseAsync), Editor);
        Add("editor.action.insertSnippet", "Insert Snippet", "Snippets", Ui(shell.InsertSnippetAsync), Editor);
        Add("bookmarks.toggle", "Toggle Bookmark", "Bookmarks", Ui(shell.ToggleBookmark), Editor);
        Add("bookmarks.next", "Next Bookmark", "Bookmarks", Ui(() => shell.NextBookmarkAsync(1)));
        Add("bookmarks.previous", "Previous Bookmark", "Bookmarks", Ui(() => shell.NextBookmarkAsync(-1)));
        Add("bookmarks.clearAll", "Clear All Bookmarks", "Bookmarks", Ui(() => shell.Bookmarks.Clear()));
        Add("editor.action.codeCleanup", "Code Cleanup", "Editor", Ui(shell.CodeCleanupAsync), Editor);
        Add("editor.action.duplicateSelection", "Duplicate Selection or Line", "Editor", OnEditor(c => c.DuplicateLines()), Editor);
        Add("editor.action.moveLinesUpAction", "Move Line Up", "Editor", OnEditor(c => c.MoveLines(-1)), Editor);
        Add("editor.action.moveLinesDownAction", "Move Line Down", "Editor", OnEditor(c => c.MoveLines(1)), Editor);
        Add("cursorLeft", "Cursor Left", "Editor", OnEditor(c => c.MoveCaret(CaretMove.Left)), Editor, palette: false);
        Add("cursorRight", "Cursor Right", "Editor", OnEditor(c => c.MoveCaret(CaretMove.Right)), Editor, palette: false);
        Add("cursorUp", "Cursor Up", "Editor", OnEditor(c => c.MoveCaret(CaretMove.Up)), Editor, palette: false);
        Add("cursorDown", "Cursor Down", "Editor", OnEditor(c => c.MoveCaret(CaretMove.Down)), Editor, palette: false);
        Add("cursorHome", "Cursor to Line Start", "Editor", OnEditor(c => c.MoveCaret(CaretMove.LineStart)), Editor, palette: false);
        Add("cursorEnd", "Cursor to Line End", "Editor", OnEditor(c => c.MoveCaret(CaretMove.LineEnd)), Editor, palette: false);
        Add("cursorWordLeft", "Cursor Word Left", "Editor", OnEditor(c => c.MoveCaret(CaretMove.WordLeft)), Editor, palette: false);
        Add("cursorWordRight", "Cursor Word Right", "Editor", OnEditor(c => c.MoveCaret(CaretMove.WordRight)), Editor, palette: false);
        Add("cursorPageUp", "Cursor Page Up", "Editor", OnEditor(c => c.MoveCaret(CaretMove.PageUp)), Editor, palette: false);
        Add("cursorPageDown", "Cursor Page Down", "Editor", OnEditor(c => c.MoveCaret(CaretMove.PageDown)), Editor, palette: false);
        Add("cursorTop", "Cursor to Document Start", "Editor", OnEditor(c => c.MoveCaret(CaretMove.DocumentStart)), Editor, palette: false);
        Add("cursorBottom", "Cursor to Document End", "Editor", OnEditor(c => c.MoveCaret(CaretMove.DocumentEnd)), Editor, palette: false);
        Add("deleteRight", "Delete Right", "Editor", OnEditor(c => c.DeleteRight()), Editor, palette: false);
        Add("editor.action.setSelectionAnchor", "Set Selection Anchor", "Editor", OnEditor(c => c.SetMark()), Editor);
        Add("editor.action.cancelSelectionAnchor", "Cancel Selection Anchor", "Editor", OnEditor(c => c.CancelMark()), Editor);
        Add("editor.action.cutToLineEnd", "Cut to End of Line", "Editor", OnEditor(c => c.CutToLineEnd()), Editor);
        Add("editor.action.clipboardCutAction", "Cut Selection", "Editor", OnEditor(c => c.CutSelection()), Editor, palette: false);
        Add("editor.action.clipboardCopyAction", "Copy Selection", "Editor", OnEditor(c => c.CopySelection()), Editor, palette: false);
        Add("editor.action.smartSelect.expand", "Expand Selection", "Editor", OnEditorAsync(c => c.ExpandSelectionAsync()), Editor);
        Add("editor.action.smartSelect.shrink", "Shrink Selection", "Editor", OnEditor(c => c.ShrinkSelection()), Editor);
        Add("editor.action.pasteFromClipboardRing", "Paste from Clipboard Ring", "Editor", Ui(shell.PasteFromClipboardRingAsync), Editor);
        Add("editor.action.pasteJsonAsClasses", "Paste JSON as Classes", "Editor", Ui(shell.PasteJsonAsClassesAsync), Editor);
        Add("workbench.openWithHexViewer", "Open With Hex Viewer", "File", Ui(() => shell.OpenWithHexViewer()));
        Add("workbench.openWithResourceEditor", "Open With Resource Editor", "File", Ui(() => shell.OpenWithResourceEditor()));
        Add("workbench.editorConfigSettings", "EditorConfig Settings", "Preferences", Ui(() => shell.OpenEditorConfigSettings()));
        Add("editor.action.pasteXmlAsClasses", "Paste XML as Classes", "Editor", Ui(shell.PasteXmlAsClassesAsync), Editor);
        Add("editor.action.fontZoomIn", "Zoom In (Editor)", "Editor", OnEditor(c => c.Zoom *= 1.1), Editor);
        Add("editor.action.fontZoomOut", "Zoom Out (Editor)", "Editor", OnEditor(c => c.Zoom /= 1.1), Editor);
        Add("editor.action.fontZoomReset", "Reset Zoom (Editor)", "Editor", OnEditor(c => c.Zoom = 1), Editor);
        Add("workbench.action.localHistory", "Show Local History", "File", Ui(shell.ShowLocalHistoryAsync), Editor);
        Add("editor.action.surroundWithSnippet", "Surround With", "Snippets", Ui(shell.SurroundWithAsync), Editor);
        Add("workbench.action.openSnippets", "Configure User Snippets", "Snippets", Ui(() => shell.OpenUserSnippetsAsync()));
        Add("snippets.manager", "Code Snippets Manager…", "Snippets", Ui(() => shell.OpenSnippetsManager()));
        Add("snippets.importVisualStudio", "Import Snippets (.snippet)…", "Snippets", Ui(shell.ImportVisualStudioSnippetsAsync));
        Add("editor.action.peekDefinition", "Peek Definition", "Editor", Ui(shell.PeekDefinitionAsync), Editor);
        Add("editor.action.showCallHierarchy", "Show Call Hierarchy", "Editor", Ui(shell.ShowCallHierarchyAsync), Editor);
        Add("editor.action.showTypeHierarchy", "Show Type Hierarchy", "Editor", Ui(shell.ShowTypeHierarchyAsync), Editor);
        Add("editor.action.showHelp", "Help on Symbol (F1 Help)", "Help", Ui(shell.ShowHelpAsync), Editor);
        Add("editor.action.marker.next", "Go to Next Problem", "Editor", Ui(() => shell.GoToProblem(1)), Editor);
        Add("editor.action.marker.prev", "Go to Previous Problem", "Editor", Ui(() => shell.GoToProblem(-1)), Editor);
        Add("workbench.action.navigateToLastEditLocation", "Go to Last Edit Location", "Go", Ui(shell.GoToLastEditAsync));
        Add("editor.action.toggleFold", "Toggle Outlining Expansion", "Editor", OnEditor(c => c.ToggleFoldAtCaret()), Editor);
        Add("editor.action.toggleAllFolds", "Toggle All Outlining", "Editor", OnEditor(c => c.ToggleAllFolded()), Editor);
        Add("editor.action.foldAll", "Collapse to Definitions", "Editor", OnEditor(c => c.CollapseToDefinitions()), Editor);
        Add("editor.action.unfoldAll", "Expand All Outlining", "Editor", OnEditor(c => c.SetAllFolded(false)), Editor);
        Add("editor.action.find", "Find", "Edit", OnEditor(c => OpenSearch(c, replace: false)), Editor);
        Add("editor.action.replace", "Replace", "Edit", OnEditor(c => OpenSearch(c, replace: true)), Editor);
        Add("editor.action.findNext", "Find Next", "Edit", OnEditor(c => c.Search.FindNext()), Editor);
        Add("editor.action.findPrevious", "Find Previous", "Edit", OnEditor(c => c.Search.FindPrevious()), Editor);
        Add("editor.action.gotoLine", "Go to Line…", "Edit", Ui(() => GoToLineAsync(shell)), Editor);
        Add("editor.action.insertCursorAbove", "Add Caret Above", "Edit", OnEditor(c => c.MultiCaret.AddCaretVertically(-1)), Editor);
        Add("editor.action.insertCursorBelow", "Add Caret Below", "Edit", OnEditor(c => c.MultiCaret.AddCaretVertically(+1)), Editor);
        Add("editor.action.addSelectionToNextFindMatch", "Insert Next Matching Caret", "Edit", OnEditor(c => c.MultiCaret.SelectNextOccurrence()), Editor);
        Add("editor.action.selectHighlights", "Insert Carets at All Matches", "Edit", OnEditor(c => c.MultiCaret.SelectNextOccurrence(all: true)), Editor);
        Add("editor.action.referenceSearch", "Find All References", "Editor", Ui(shell.FindReferencesAsync), Editor);

        // The C# host's references CodeLens runs VS Code's command (InlineInfoFeatures.ReferencesCommand) with its
        // [uri, position]: the lens's symbol, in whichever pane was clicked (the split pane's caret isn't the primary's).
        Add("editor.action.showReferences", "Show References", "Editor", async (args, _) =>
        {
            await Infrastructure.Ui.RunAsync(() => shell.ShowReferencesAsync(args)).ConfigureAwait(false);
            return null;
        }, Editor, palette: false);
        Add("editor.action.rename", "Rename…", "Editor", Ui(shell.RenameSymbolAsync), Editor);
        Add("editor.action.quickFix", "Quick Actions and Refactorings…", "Editor", Ui(shell.ShowCodeActionsAsync), Editor);
        Add("editor.action.formatDocument", "Format Document", "Editor", Ui(() => shell.FormatAsync(selectionOnly: false)), Editor);
        Add("editor.action.commentLine", "Toggle Line Comment", "Editor", OnEditor(c => c.Comment(CommentAction.Toggle)), Editor);
        Add("markdown.showPreviewToSide", "Open Preview to the Side", "Markdown", Ui(() => shell.ShowMarkdownPreview()), Editor);
        Add("markdown.togglePreview", "Toggle Preview", "Markdown", Ui(shell.ToggleMarkdownPreview), Editor);
        Add("editor.action.addCommentLine", "Comment Selection", "Editor", OnEditor(c => c.Comment(CommentAction.Comment)), Editor);
        Add("editor.action.removeCommentLine", "Uncomment Selection", "Editor", OnEditor(c => c.Comment(CommentAction.Uncomment)), Editor);
        Add("editor.action.triggerWordCompletion", "Complete Word", "Editor", OnEditor(c => c.CompleteWords()), Editor);
        Add("editor.action.formatSelection", "Format Selection", "Editor", Ui(() => shell.FormatAsync(selectionOnly: true)), Editor);
        Add("workbench.action.gotoAll", "Go To All…", "Edit", Ui(shell.GoToAllAsync));
        Add("workbench.action.findInFiles", "Find in Files", "Edit", Ui(shell.FindInFiles));
        Add("workbench.action.replaceInFiles", "Replace in Files", "Edit", Ui(shell.ReplaceInFiles));
        Add("editor.action.changeEndOfLine", "Change Line Endings…", "Edit", Ui(shell.ChangeEndOfLineAsync), Editor);

        Add("file.saveAll", "Save All", "File", Ui(shell.SaveAllAsync));
        Add("workbench.navigateBack", "Navigate Backward", "View", Ui(shell.NavigateBackAsync));
        Add("workbench.navigateForward", "Navigate Forward", "View", Ui(shell.NavigateForwardAsync));
        Add("workbench.switchDocument", "Switch Document", "Window", Ui(() => shell.SwitchDocument(+1)), "activeDocumentKind");
        Add("workbench.switchDocumentBack", "Switch Document Back", "Window", Ui(() => shell.SwitchDocument(-1)), "activeDocumentKind");
        Add("workbench.nextDocument", "Next Document", "Window", Ui(() => shell.CycleDocument(+1)), "activeDocumentKind");
        Add("workbench.previousDocument", "Previous Document", "Window", Ui(() => shell.CycleDocument(-1)), "activeDocumentKind");
        Add("workbench.showOpenDocuments", "Open Documents…", "Window", Ui(shell.ShowOpenDocumentsAsync), "activeDocumentKind");
        Add("workbench.copyDocumentPath", "Copy Full Path", "File", Ui(shell.CopyActiveDocumentPathAsync), "activeDocumentKind", palette: false);
        Add("workbench.revealDocument", OperatingSystem.IsMacOS() ? Localizer.Get("command.workbench.revealDocument.mac", "Reveal in Finder") : Localizer.Get("command.workbench.revealDocument.other", "Open Containing Folder"), "File", Ui(shell.RevealActiveDocument), "activeDocumentKind", palette: false);
        Add("workbench.keepEditor", "Keep Open (Promote Preview Tab)", "Window", Ui(() =>
        {
            if (shell.Layout.ActiveDocument is { } document)
            {
                document.IsPreview = false;
            }
        }), "activeDocumentKind");
        Add("workbench.pinEditor", "Pin or Unpin Tab", "Window", Ui(() =>
        {
            if (shell.Layout.ActiveDocument is { } document)
            {
                shell.Layout.SetPinned(document, !document.IsPinned);
            }
        }), "activeDocumentKind");
        Add("workbench.closeUnpinnedDocuments", "Close All But Pinned", "Window", Ui(shell.CloseUnpinnedDocumentsAsync), "activeDocumentKind");
        Add("workbench.closeAllDocuments", "Close All Documents", "Window", Ui(() => shell.CloseAllDocumentsAsync(exceptActive: false)), "activeDocumentKind");
        Add("workbench.closeOtherDocuments", "Close All But This", "Window", Ui(() => shell.CloseAllDocumentsAsync(exceptActive: true)), "activeDocumentKind");
        Add("workbench.closeDocumentsToTheRight", "Close All to the Right", "Window", Ui(shell.CloseDocumentsToTheRightAsync), "activeDocumentKind");
        Add("workbench.compareFiles", "Compare Files…", "File", Ui(() => shell.CompareFilesAsync(withActive: false)));
        Add("workbench.compareActiveWith", "Compare Active File With…", "File", Ui(() => shell.CompareFilesAsync(withActive: true)), Editor);
        Add("analysis.syntaxVisualizer", "Syntax Visualizer", "View", Ui(shell.ShowSyntaxVisualizer));
        Add("analysis.codeMetrics.solution", "Calculate Code Metrics for Solution", "Analyze", Ui(() => shell.CalculateCodeMetricsAsync(projectOnly: false)));
        Add("analysis.codeMetrics.project", "Calculate Code Metrics for Project", "Analyze", Ui(() => shell.CalculateCodeMetricsAsync(projectOnly: true)), Editor);
        Add("workbench.splitEditorRight", "Split Editor Right", "Window", Ui(() => shell.SplitActiveEditor(below: false)), Editor);
        Add("workbench.splitEditorDown", "Split Editor Down", "Window", Ui(() => shell.SplitActiveEditor(below: true)), Editor);
        Add("workbench.toggleEditorSplit", "Split", "Window", Ui(shell.ToggleEditorSplit), Editor);
    }

    private static void OpenSearch(CodeEditorController controller, bool replace)
    {
        // As in the classic IDE: a word or a line's text selected is what to find; lines selected are where to look.
        var selection = controller.Editor.TextArea.Selection;
        if (!selection.IsEmpty && !selection.IsMultiline)
        {
            controller.Search.SearchPattern = selection.GetText();
        }

        controller.Search.IsReplaceMode = replace;
        controller.Search.Open();
        if (!selection.IsEmpty && selection.IsMultiline)
        {
            controller.Search.UseSelectionAsScope();
        }
        else if (controller.Search.Scope == ViewModels.FindScopes.Selection)
        {
            controller.Search.Scope = ViewModels.FindScopes.CurrentDocument; // no lines selected now
        }

        controller.Search.Reactivate();
    }

    private static async Task GoToLineAsync(ShellHost shell)
    {
        if (shell.ActiveEditor is not { Controller: { } controller } editor)
        {
            return;
        }

        var lines = editor.Model.Text.LineCount;
        var go = Localizer.Get("msg.builtInsEditor.go", "Go");
        var result = await shell.Dialogs.ShowAsync(new DialogRequest(
            Localizer.Get("msg.builtInsEditor.goToLine", "Go to Line"),
            Localizer.Format("msg.builtInsEditor.lineNumber", "Line number (1–{0}):", lines),
            [go, Localizer.Get("msg.builtInsEditor.cancel", "Cancel")])
        {
            Input = controller.Caret.Line.ToString(CultureInfo.InvariantCulture),
            Validate = text => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= lines ? null : Localizer.Format("msg.builtInsEditor.enterANumberFrom1To", "Enter a number from 1 to {0}.", lines),
        }).ConfigureAwait(true);
        if (result.Button == go && int.TryParse(result.Input, NumberStyles.Integer, CultureInfo.InvariantCulture, out var line))
        {
            controller.Navigate(new LanguageServices.Protocol.Position(line - 1, 0));
        }
    }
}
