namespace Codalus.Plugins;

/// <summary>
/// An element of a declarative view (D2, API 1.0, M22a). A plugin describes its view as a tree of these and the IDE
/// renders it with its own controls, in its theme, with no plugin UI code. Use the factory methods; <see cref="Kind"/>
/// is one of <c>stack</c>, <c>text</c>, <c>button</c>, <c>textbox</c>, <c>checkbox</c>, <c>dropdown</c>,
/// <c>table</c>, <c>toolbar</c> and <c>separator</c>, and since API 1.5.0 <c>tree</c>, its <c>item</c>s and
/// <c>menubutton</c>. Elements the user acts on need an <see cref="Id"/>.
/// </summary>
/// <param name="Kind">What the element is.</param>
public sealed record ViewNode(string Kind)
{
    /// <summary>The element's id within its view: events name it, and input survives updates by it.</summary>
    public string? Id { get; init; }

    /// <summary>A text's text, a button's or a check box's label.</summary>
    public string? Text { get; init; }

    /// <summary>Text: <c>heading</c>, <c>muted</c> or <c>code</c>; button: <c>primary</c>.</summary>
    public string? Style { get; init; }

    /// <summary>
    /// A text box's text, or a dropdown's selected option. A table's selected row's index (since 1.1), or with
    /// <see cref="MultiSelect"/> its selected rows' indexes, comma-separated (since 1.4.0).
    /// </summary>
    public string? Value { get; init; }

    /// <summary>A text box's hint while it's empty.</summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// A check box's state. On a <see cref="TreeItem"/> (since 1.6.0), a check box before the item: <c>change</c> events
    /// with the item's id and <c>true</c> or <c>false</c>; Space checks the selected items. A box the user changed keeps
    /// their state when the view is set again with the same value here (since 1.6.0).
    /// </summary>
    public bool? Checked { get; init; }

    /// <summary>The element is shown but can't be used.</summary>
    public bool Disabled { get; init; }

    /// <summary>A dropdown's options.</summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>A table's column headers.</summary>
    public IReadOnlyList<string>? Columns { get; init; }

    /// <summary>A table's rows, one string per column.</summary>
    public IReadOnlyList<IReadOnlyList<string>>? Rows { get; init; }

    /// <summary>
    /// A table's id per row, in the order of <see cref="Rows"/> (since API 1.4.0): what the commands of its row menu (the
    /// manifest's menu location <c>view/row</c>) get for the chosen rows, a path or a key that stays the row's when the view
    /// is set again. Without it, a row's id is its index.
    /// </summary>
    public IReadOnlyList<string>? RowIds { get; init; }

    /// <summary>
    /// A table's short value per row that the when-clauses of its row menu read as <c>viewRowContext</c> (since API 1.4.0),
    /// <c>pending</c> or <c>excluded</c>, so a menu offers what applies to the row.
    /// </summary>
    public IReadOnlyList<string>? RowContexts { get; init; }

    /// <summary>
    /// Whether several of a table's rows can be selected (Ctrl and Shift, since API 1.4.0): its row menu's commands get every
    /// selected row, and its <c>select</c> event the selected rows' indexes, comma-separated, as the value.
    /// </summary>
    public bool MultiSelect { get; init; }

    /// <summary>A stack's or a toolbar's elements.</summary>
    public IReadOnlyList<ViewNode>? Children { get; init; }

    /// <summary>A stack's direction: <c>vertical</c> (default) or <c>horizontal</c>.</summary>
    public string? Orientation { get; init; }

    /// <summary>A tree item's muted text after its label (since API 1.5.0): a folder's path, a change's kind.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// A tree item's icon (since API 1.5.0): a name of the IDE's icon set (<c>folder</c>, <c>file</c>, <c>check</c>…), or
    /// <c>file:&lt;name&gt;</c> or <c>folder:&lt;name&gt;</c> for the icon theme's icon of that file or folder, as Solution
    /// Explorer shows it (<c>file:Program.cs</c>).
    /// </summary>
    public string? Icon { get; init; }

    /// <summary>A tree item's short value that the when-clauses of its row menu read as <c>viewRowContext</c> (since API 1.5.0).</summary>
    public string? Context { get; init; }

    /// <summary>Whether a tree item with children starts expanded (since API 1.5.0; the default).</summary>
    public bool? Expanded { get; init; }

    /// <summary>Elements one under the other.</summary>
    public static ViewNode Stack(params ViewNode[] children) => new("stack") { Children = children };

    /// <summary>
    /// Elements side by side, wrapping when the row is full. A row with a text box (since API 1.6.0) doesn't wrap: its text
    /// boxes share the width the other elements leave, as a path with a Browse… button beside it.
    /// </summary>
    public static ViewNode Row(params ViewNode[] children) => new("stack") { Children = children, Orientation = "horizontal" };

    /// <summary>A heading.</summary>
    public static ViewNode Heading(string text) => new("text") { Text = text, Style = "heading" };

    /// <summary>A text, plain or <c>muted</c> or <c>code</c>, or since 1.6.0 <c>error</c> (what's wrong with a dialog's values).</summary>
    public static ViewNode Label(string text, string? style = null) => new("text") { Text = text, Style = style };

    /// <summary>A button: a <c>click</c> event.</summary>
    public static ViewNode Button(string id, string text, bool primary = false) => new("button") { Id = id, Text = text, Style = primary ? "primary" : null };

    /// <summary>A text box: a <c>change</c> event with its text when the user presses Enter or leaves it.</summary>
    public static ViewNode TextBox(string id, string? value = null, string? placeholder = null) => new("textbox") { Id = id, Value = value, Placeholder = placeholder };

    /// <summary>A check box: a <c>change</c> event with <c>true</c> or <c>false</c>.</summary>
    public static ViewNode CheckBox(string id, string text, bool isChecked) => new("checkbox") { Id = id, Text = text, Checked = isChecked };

    /// <summary>A dropdown: a <c>change</c> event with the chosen option.</summary>
    public static ViewNode Dropdown(string id, IReadOnlyList<string> options, string? selected = null) => new("dropdown") { Id = id, Options = options, Value = selected };

    /// <summary>A table: <c>select</c> and <c>activate</c> events with the row's index.</summary>
    public static ViewNode Table(string id, IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows) => new("table") { Id = id, Columns = columns, Rows = rows };

    /// <summary>A row of buttons.</summary>
    public static ViewNode Toolbar(params ViewNode[] buttons) => new("toolbar") { Children = buttons };

    /// <summary>
    /// A tree of <see cref="TreeItem"/>s (since API 1.5.0): <c>select</c> events with the selected items' ids, one per line,
    /// as the value; <c>activate</c> (double-click, Enter) with the item's id as the value. Its <see cref="Value"/> is the
    /// selected ids, one per line; with <see cref="MultiSelect"/> several are selected with Ctrl and Shift. Its row menu
    /// (<c>view/row</c>) gets the items' ids and reads their <see cref="Context"/>.
    /// </summary>
    public static ViewNode Tree(string id, params ViewNode[] items) => new("tree") { Id = id, Children = items };

    /// <summary>An item of a <see cref="Tree"/> (since API 1.5.0): its id (what events and row menus get), label and children.</summary>
    public static ViewNode TreeItem(string id, string text, params ViewNode[] children) => new("item") { Id = id, Text = text, Children = children };

    /// <summary>A button drawn as a link (since API 1.5.0): <c>Exclude All</c>, <c>Detected: 3 add(s)</c>.</summary>
    public static ViewNode Link(string id, string text) => new("button") { Id = id, Text = text, Style = "link" };

    /// <summary>
    /// A button that opens a menu of <paramref name="items"/> (since API 1.5.0): <c>Actions ▾</c>. Choosing one raises its
    /// <c>click</c>; a <see cref="Separator"/> separates them.
    /// </summary>
    public static ViewNode MenuButton(string id, string text, params ViewNode[] items) => new("menubutton") { Id = id, Text = text, Children = items };

    /// <summary>
    /// A text box of several lines (since API 1.5.0): Enter starts a new line, and Ctrl+Enter (Cmd+Enter on macOS) raises a
    /// <c>submit</c> event with the text, as a comment box's Check In. <c>change</c> comes when it loses the focus.
    /// </summary>
    public static ViewNode TextArea(string id, string? value = null, string? placeholder = null) => new("textbox") { Id = id, Value = value, Placeholder = placeholder, Style = "multiline" };

    /// <summary>A line between elements.</summary>
    public static ViewNode Separator() => new("separator");
}

/// <summary>
/// What the user did in a declarative view: <c>click</c> (a button), <c>change</c> (a text box's text when confirmed,
/// a check box, a dropdown: <see cref="Value"/>), <c>select</c> (a table row, <see cref="Row"/>) or <c>activate</c>
/// (a table row double-clicked or Enter).
/// </summary>
/// <param name="ElementId">The element's id.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Value">The new value, for a change; for a select in a <see cref="ViewNode.MultiSelect"/> table, the selected rows' indexes, comma-separated.</param>
/// <param name="Row">The table row, for a select (the first selected) or an activate.</param>
public sealed record ViewEvent(string ElementId, string Kind, string? Value = null, int? Row = null);

/// <summary>A file opened in a plugin's custom editor.</summary>
/// <param name="ViewId">The declarative view to fill, and the id the editor's calls use.</param>
/// <param name="Path">The file's path.</param>
/// <param name="Text">The file's text when it opened.</param>
public sealed record CustomEditorDocument(string ViewId, string Path, string Text);

/// <summary>
/// A custom editor (API 1.0, M22a): files matching the manifest's <c>customEditors</c> open in a document whose content
/// is a declarative view the plugin sets with <see cref="IWindow.SetView"/>. To change the file, the plugin gives its
/// new text with <see cref="IWindow.SetCustomEditorText"/>; the user saves it.
/// </summary>
public interface ICustomEditorProvider
{
    /// <summary>A file opened: fill its view (<see cref="CustomEditorDocument.ViewId"/>) and handle its events.</summary>
    Task OpenAsync(CustomEditorDocument document, CancellationToken cancellationToken);

    /// <summary>Its document closed.</summary>
    Task CloseAsync(string viewId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// A toolbar or status bar control's state at run time (since API 1.5.0, <see cref="IWindow.SetToolbarItem"/>). A null
/// keeps what the control has: the manifest's, or what was set before.
/// </summary>
public sealed record ToolbarItemState
{
    /// <summary>A button's, check box's or label's text.</summary>
    public string? Text { get; init; }

    /// <summary>A drop-down's chosen option, or a search box's text.</summary>
    public string? Value { get; init; }

    /// <summary>A drop-down's options.</summary>
    public IReadOnlyList<string>? Options { get; init; }

    /// <summary>A check box's state.</summary>
    public bool? Checked { get; init; }

    /// <summary>Whether the user can use it.</summary>
    public bool? Enabled { get; init; }

    /// <summary>The text shown on hover.</summary>
    public string? Tooltip { get; init; }
}
