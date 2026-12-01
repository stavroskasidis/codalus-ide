using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Codalus.LanguageServices.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;
using Codalus.Workbench.WinForms;
using ActionItem = Codalus.Workbench.WinForms.DesignerActionItem;

namespace Codalus.Shell.ViewModels;

/// <summary>An item of a smart tag's panel: a header, a text, a property (edited in place) or a link that runs a method.</summary>
public sealed class DesignerActionRowViewModel : ObservableObject
{
    private readonly WinFormsDesignerDocument _document;
    private readonly string _component;
    private string _text;

    internal DesignerActionRowViewModel(WinFormsDesignerDocument document, string component, ActionItem item)
    {
        _document = document;
        _component = component;
        Item = item;
        _text = item.Value ?? string.Empty;
        Options = [.. item.StandardValues ?? []];
        RunCommand = new RelayCommand(() => _ = Run(), () => !item.Unavailable);
    }

    internal ActionItem Item { get; }

    /// <summary>The designer's text without its mnemonic marker ("&amp;Insert Standard Items"), as the classic panel's labels show it.</summary>
    public string Title => DesignerMnemonics.Strip(Item.DisplayName);

    public string Description => Item.Unavailable
        ? Localizer.Get("msg.winFormsDesigner.actionUnavailable", "This action opens a Windows Forms dialog the designer doesn't show.")
        : Item.Description ?? Title;

    public bool IsHeader => Item.Kind == DesignerActionKinds.Header;

    public bool IsText => Item.Kind == DesignerActionKinds.Text;

    public bool IsMethod => Item.Kind == DesignerActionKinds.Method;

    public bool IsProperty => Item.Kind == DesignerActionKinds.Property;

    public bool IsBoolean => IsProperty && Item.Editor == DesignerEditors.Boolean;

    public bool IsChoice => IsProperty && Item.Editor != DesignerEditors.Boolean && Options.Count > 0;

    public bool IsTextEditor => IsProperty && Item.Editor != DesignerEditors.Boolean && Options.Count == 0;

    public bool IsAvailable => !Item.Unavailable;

    public IReadOnlyList<string> Options { get; }

    public ICommand RunCommand { get; }

    /// <summary>A bool property's check box.</summary>
    public bool IsChecked
    {
        get => string.Equals(_text, "True", StringComparison.OrdinalIgnoreCase);
        set => _ = SetValueAsync(value ? "True" : "False");
    }

    /// <summary>A choice's selected value.</summary>
    public string? Selected
    {
        get => _text;
        set
        {
            if (value is not null && value != _text)
            {
                _ = SetValueAsync(value);
            }
        }
    }

    /// <summary>A text property's value, set when the box loses focus.</summary>
    public string Text
    {
        get => _text;
        set
        {
            if (value != _text)
            {
                _ = SetValueAsync(value ?? string.Empty);
            }
        }
    }

    public Task Run() => _document.InvokeActionAsync(_component, Item, text: null);

    public Task SetValueAsync(string value)
    {
        _text = value;
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(IsChecked));
        return _document.InvokeActionAsync(_component, Item, value);
    }
}

/// <summary>
/// A component's smart tag panel (M41b): its designer actions, as the classic IDE's panel shows them (headers,
/// properties edited in place, links that run methods), from the designer host's action lists.
/// </summary>
public sealed class DesignerActionPanelViewModel
{
    internal DesignerActionPanelViewModel(WinFormsDesignerDocument document, string component, IEnumerable<ActionItem> items)
    {
        Component = component;
        Title = Localizer.Format("msg.winFormsDesigner.actionsTitle", "{0} Tasks", document.Find(component)?.Type is { } type ? type[(type.LastIndexOf('.') + 1)..] : component);
        Rows = [.. items.Select(i => new DesignerActionRowViewModel(document, component, i))];
        CloseCommand = new RelayCommand(document.CloseActions);
    }

    public string Component { get; }

    public string Title { get; }

    public IReadOnlyList<DesignerActionRowViewModel> Rows { get; }

    public bool IsEmpty => Rows.Count == 0;

    public ICommand CloseCommand { get; }

    /// <summary>The row with this title (tests).</summary>
    public DesignerActionRowViewModel? Row(string title) => Rows.FirstOrDefault(r => r.Title == title);
}

/// <summary>An item in a collection editor: a component (its name and text), a value (its text, or a table style's size type and size), a list view's item, an image's key.</summary>
public sealed class DesignerCollectionItemViewModel : ObservableObject
{
    private string _text;
    private string _sizeType;
    private string _size;

    public DesignerCollectionItemViewModel(DesignerCollectionItem item)
    {
        Item = item;
        _text = item.Text ?? item.Display ?? string.Empty;
        var (sizeType, size) = Style(item.Value);
        _sizeType = sizeType;
        _size = size;
    }

    public DesignerCollectionItem Item { get; }

    public string? Name => Item.Name;

    public string Display => Item.Name is { } name && Item.Type is not null ? $"{name}   {Item.Type[(Item.Type.LastIndexOf('.') + 1)..]}" : Item.Display ?? _text;

    public string Text
    {
        get => _text;
        set => SetField(ref _text, value ?? string.Empty);
    }

    /// <summary>A table style's size type (<c>Absolute</c>, <c>Percent</c>, <c>AutoSize</c>) and size.</summary>
    public string SizeType
    {
        get => _sizeType;
        set => SetField(ref _sizeType, value ?? "Percent");
    }

    public string Size
    {
        get => _size;
        set => SetField(ref _size, value ?? string.Empty);
    }

    public static IReadOnlyList<string> SizeTypes { get; } = ["Absolute", "Percent", "AutoSize"];

    private static (string, string) Style(DesignerValue? value) =>
        value is { Kind: DesignerValueKinds.New, Arguments: { } arguments }
            ? (arguments.FirstOrDefault()?.Members?.FirstOrDefault() ?? "AutoSize", arguments.Length > 1 ? arguments[1].Value ?? "0" : "0")
            : ("Percent", "50");
}

/// <summary>
/// A collection editor (M41b), as the classic IDE's: the items listed, added (of a type, for a strip's or a grid's),
/// removed and reordered, a component item's properties in a grid of their own. Component items (columns, menu items,
/// tab pages) and images change as you edit (each change undoable); texts (a list's items, a list view's), and a
/// table's styles, change together with OK.
/// </summary>
public sealed class DesignerCollectionEditorViewModel : ObservableObject
{
    private readonly WinFormsDesignerDocument _document;
    private DesignerCollectionItemViewModel? _selected;
    private string _itemType;
    private string _text = string.Empty;
    private bool _isBusy;

    internal DesignerCollectionEditorViewModel(WinFormsDesignerDocument document, string component, DesignerCollectionInfo info)
    {
        _document = document;
        Component = component;
        Info = info;
        _itemType = info.ItemTypes[0];
        Title = Localizer.Format("msg.winFormsDesigner.collectionTitle", "{0}.{1}", component, info.Property);
        AddCommand = new RelayCommand(() => _ = AddAsync());
        RemoveCommand = new RelayCommand(() => _ = RemoveAsync());
        MoveUpCommand = new RelayCommand(() => _ = MoveAsync(-1));
        MoveDownCommand = new RelayCommand(() => _ = MoveAsync(1));
        OkCommand = new RelayCommand(() => _ = OkAsync());
        CloseCommand = new RelayCommand(document.CloseCollectionEditor);
        Grid.ValueRejected += (_, e) => _ = PropertiesWindowViewModel.ShowRejectedAsync(document.Shell.Dialogs, Grid, e);
    }

    /// <summary>The document's values changed (an item's part set, a reset): the item grid reads them again, in place.</summary>
    internal void OnPropertiesChanged() => _ = LoadPropertiesAsync();

    public string Component { get; }

    public DesignerCollectionInfo Info { get; }

    public string Title { get; }

    public ObservableCollection<DesignerCollectionItemViewModel> Items { get; } = [];

    /// <summary>The selected component item's properties (#68: the shared property grid, refreshed in place after each change).</summary>
    public PropertyGridViewModel Grid { get; } = new();

    /// <summary>The selected item's properties (the grid's top-level rows).</summary>
    public IReadOnlyList<PropertyRowViewModel> Properties => [.. Grid.Categories.SelectMany(c => c.Rows)];

    /// <summary>Strings edited as text, a line each (a list's items, a list view's items): the String Collection Editor.</summary>
    public bool IsText => Info.Kind == DesignerCollections.Locals || (Info.Kind == DesignerCollections.Values && Info.ItemTypes[0] == "System.String");

    /// <summary>A table's column or row styles: a size type and a size each.</summary>
    public bool IsStyles => Info.Kind == DesignerCollections.Values && !IsText;

    /// <summary>Items added and removed as you go (components, images), as opposed to with OK.</summary>
    public bool IsLive => Info.Kind is DesignerCollections.Components or DesignerCollections.Images;

    public bool IsList => !IsText;

    public bool HasProperties => Info.Kind == DesignerCollections.Components;

    public bool HasItemTypes => Info.ItemTypes.Length > 1;

    /// <summary>The types new items can have (a tool strip's buttons, labels, separators…), by their simple names.</summary>
    public IReadOnlyList<string> ItemTypes => [.. Info.ItemTypes.Select(t => t[(t.LastIndexOf('.') + 1)..])];

    public string ItemType
    {
        get => _itemType[(_itemType.LastIndexOf('.') + 1)..];
        set => _itemType = Info.ItemTypes.FirstOrDefault(t => t.EndsWith("." + value, StringComparison.Ordinal)) ?? Info.ItemTypes[0];
    }

    public string Text
    {
        get => _text;
        set => SetField(ref _text, value ?? string.Empty);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetField(ref _isBusy, value);
    }

    public DesignerCollectionItemViewModel? Selected
    {
        get => _selected;
        set
        {
            if (SetField(ref _selected, value))
            {
                _ = LoadPropertiesAsync();
            }
        }
    }

    public ICommand AddCommand { get; }

    public ICommand RemoveCommand { get; }

    public ICommand MoveUpCommand { get; }

    public ICommand MoveDownCommand { get; }

    public ICommand OkCommand { get; }

    public ICommand CloseCommand { get; }

    /// <summary>The items from the designer host (after each change of a live collection).</summary>
    public async Task RefreshAsync(string? select = null)
    {
        var result = await _document.CollectionItemsAsync(Component, Info.Property).ConfigureAwait(true);
        var selected = select ?? _selected?.Name;
        Items.Clear();
        foreach (var item in result?.Items ?? [])
        {
            Items.Add(new DesignerCollectionItemViewModel(item));
        }

        Text = string.Join("\n", Items.Select(i => i.Text));
        Selected = Items.FirstOrDefault(i => i.Name is not null && i.Name == selected) ?? (Items.Count > 0 && IsLive ? Items[^1] : null);
    }

    private async Task LoadPropertiesAsync()
    {
        if (!HasProperties || _selected?.Name is not { } name)
        {
            Grid.Clear();
            return;
        }

        var rows = await _document.ItemRowsAsync(name).ConfigureAwait(true);
        if (_selected?.Name != name)
        {
            return;
        }

        Grid.Context = name;
        Grid.Show([.. rows.GroupBy(r => r.Category.Length == 0 ? "Misc" : r.Category).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PropertyCategoryViewModel(g.Key, [.. g.Select(r => r.Row).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)]))], alphabetical: false);
        OnPropertyChanged(nameof(Properties));
    }

    private IEnumerable<DesignerCollectionItem> Current => Items.Select(i => i.Item.Name is { } name ? new DesignerCollectionItem { Name = name } : i.Item);

    /// <summary>Add: a new component item of the chosen type (named as the classic IDE names it), an image from a file, a new style.</summary>
    public async Task AddAsync(string? imagePath = null)
    {
        switch (Info.Kind)
        {
            case DesignerCollections.Components:
            {
                var name = Info.Property == "TabPages" ? _document.NewName(_itemType) : _document.ItemName(_itemType, null);
                await ApplyAsync([.. Current, new DesignerCollectionItem { Name = name, Type = _itemType }], name).ConfigureAwait(true);
                break;
            }

            case DesignerCollections.Images:
            {
                imagePath ??= _document.Shell.Window is { } window
                    ? await window.PickFileAsync(Localizer.Get("msg.winFormsDesigner.pickImage", "Import an Image"), Localizer.Get("msg.winFormsDesigner.images", "Images"), ["*.png", "*.jpg", "*.jpeg", "*.gif", "*.bmp", "*.ico"]).ConfigureAwait(true)
                    : null;
                if (imagePath is null)
                {
                    return;
                }

                var bytes = await File.ReadAllBytesAsync(imagePath).ConfigureAwait(true);
                var key = Path.GetFileName(imagePath);
                await ApplyAsync([.. Current, new DesignerCollectionItem { Name = key, Bytes = Convert.ToBase64String(bytes) }], key).ConfigureAwait(true);
                break;
            }

            default:
                var style = new DesignerCollectionItemViewModel(new DesignerCollectionItem { Display = "Percent 50" });
                Items.Add(style);
                Selected = style;
                break;
        }
    }

    public async Task RemoveAsync()
    {
        if (_selected is not { } selected)
        {
            return;
        }

        if (IsLive)
        {
            await ApplyAsync([.. Current.Where((_, i) => Items[i] != selected)], null).ConfigureAwait(true);
            return;
        }

        Items.Remove(selected);
    }

    public async Task MoveAsync(int delta)
    {
        if (_selected is not { } selected || Items.IndexOf(selected) is var index && (index + delta < 0 || index + delta >= Items.Count))
        {
            return;
        }

        Items.Move(index, index + delta);
        if (IsLive)
        {
            await ApplyAsync([.. Current], selected.Name).ConfigureAwait(true);
        }
    }

    /// <summary>OK: texts and styles written together; a live collection is already written.</summary>
    public async Task OkAsync()
    {
        if (IsText)
        {
            var lines = Text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
            var lineItems = lines.Length == 1 && lines[0].Length == 0 ? [] : lines;
            if (Info.Kind == DesignerCollections.Locals)
            {
                // A list view's items: line i is the i-th item (its text changed), the rest new or gone.
                var existing = Items.Select(i => i.Name).ToList();
                await _document.SetCollectionAsync(Component, Info.Property,
                    [.. lineItems.Select((line, i) => new DesignerCollectionItem { Name = i < existing.Count ? existing[i] : null, Text = line })]).ConfigureAwait(true);
            }
            else
            {
                await _document.SetCollectionAsync(Component, Info.Property, [.. lineItems.Select(l => new DesignerCollectionItem { Value = DesignerValue.String(l) })]).ConfigureAwait(true);
            }
        }
        else if (IsStyles)
        {
            var styleType = Info.ItemTypes[0];
            await _document.SetCollectionAsync(Component, Info.Property, [.. Items.Select(i => new DesignerCollectionItem
            {
                Value = i.SizeType == "AutoSize"
                    ? DesignerValue.NewOf(styleType, DesignerValue.EnumOf("System.Windows.Forms.SizeType", "AutoSize"))
                    : DesignerValue.NewOf(styleType, DesignerValue.EnumOf("System.Windows.Forms.SizeType", i.SizeType),
                        DesignerValue.Float(float.TryParse(i.Size, NumberStyles.Float, CultureInfo.InvariantCulture, out var size) ? size : 0F)),
            })]).ConfigureAwait(true);
        }

        _document.CloseCollectionEditor();
    }

    private async Task ApplyAsync(IReadOnlyList<DesignerCollectionItem> items, string? select)
    {
        IsBusy = true;
        try
        {
            await _document.SetCollectionAsync(Component, Info.Property, items).ConfigureAwait(true);
            await RefreshAsync(select).ConfigureAwait(true);
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>
/// The font editor (#68, D41 question 2): a panel over the designer surface in the in-window dialog's frame (the title,
/// the component and property as its context, the buttons in the OS's order), as the classic IDE's font dialog: the
/// families from the font's Name choices, a style, a size, Strikeout and Underline, and a sample. OK sends only the parts
/// that changed, in one request: one change, one undo step (the other parts, GdiCharSet and Unit among them, kept by the
/// host's CreateInstance).
/// </summary>
public sealed class DesignerFontEditorViewModel : ObservableObject
{
    private readonly WinFormsDesignerDocument _document;
    private readonly IReadOnlyList<string> _components;
    private readonly string _path;
    private readonly (string Family, string Size, bool Bold, bool Italic, bool Strikeout, bool Underline) _initial;
    private string _family;
    private string _style;
    private string _size;
    private bool _strikeout;
    private bool _underline;

    internal DesignerFontEditorViewModel(WinFormsDesignerDocument document, IReadOnlyList<string> components, string path, string context, IReadOnlyList<string> families,
        string family, string size, bool bold, bool italic, bool strikeout, bool underline)
    {
        _document = document;
        _components = components;
        _path = path;
        Context = context;
        Families = families;
        _family = family;
        _size = size;
        _style = StyleOf(bold, italic);
        _strikeout = strikeout;
        _underline = underline;
        _initial = (family, size, bold, italic, strikeout, underline);
        OkCommand = new RelayCommand(() => _ = OkAsync());
        CancelCommand = new RelayCommand(document.CloseFontEditor);
    }

    public string Title => Localizer.Get("msg.winFormsDesigner.fontEditor", "Font");

    /// <summary>What it edits: "placeOrderButton · Font".</summary>
    public string Context { get; }

    /// <summary>The families the host lists (Font.Name's choices); empty when it lists none, and the family is typed.</summary>
    public IReadOnlyList<string> Families { get; }

    public IReadOnlyList<string> Styles { get; } =
    [
        Localizer.Get("msg.winFormsDesigner.fontRegular", "Regular"),
        Localizer.Get("msg.winFormsDesigner.fontItalic", "Italic"),
        Localizer.Get("msg.winFormsDesigner.fontBold", "Bold"),
        Localizer.Get("msg.winFormsDesigner.fontBoldItalic", "Bold Italic"),
    ];

    public IReadOnlyList<string> Sizes { get; } = ["8", "9", "10", "11", "12", "14", "16", "18", "20", "22", "24", "26", "28", "36", "48", "72"];

    private string StyleOf(bool bold, bool italic) => Styles[(bold ? 2 : 0) + (italic ? 1 : 0)];

    private int StyleIndex => Math.Max(0, Styles.ToList().IndexOf(_style));

    public string Family
    {
        get => _family;
        set => SetField(ref _family, value ?? string.Empty);
    }

    public string Style
    {
        get => _style;
        set => SetField(ref _style, value ?? Styles[0]);
    }

    public string Size
    {
        get => _size;
        set => SetField(ref _size, value ?? string.Empty);
    }

    public bool Strikeout
    {
        get => _strikeout;
        set => SetField(ref _strikeout, value);
    }

    public bool Underline
    {
        get => _underline;
        set => SetField(ref _underline, value);
    }

    public bool IsBold => StyleIndex >= 2;

    public bool IsItalic => StyleIndex % 2 == 1;

    public ICommand OkCommand { get; }

    public ICommand CancelCommand { get; }

    /// <summary>The parts that changed, as dotted paths (<c>Font.Size</c>), for every selected component.</summary>
    public IReadOnlyList<DesignerPropertyEdit> Edits()
    {
        var parts = new List<(string Part, string Text)>();
        if (_family != _initial.Family)
        {
            parts.Add(("Name", _family));
        }

        if (_size != _initial.Size)
        {
            parts.Add(("Size", _size));
        }

        if (IsBold != _initial.Bold)
        {
            parts.Add(("Bold", IsBold ? "True" : "False"));
        }

        if (IsItalic != _initial.Italic)
        {
            parts.Add(("Italic", IsItalic ? "True" : "False"));
        }

        if (_strikeout != _initial.Strikeout)
        {
            parts.Add(("Strikeout", _strikeout ? "True" : "False"));
        }

        if (_underline != _initial.Underline)
        {
            parts.Add(("Underline", _underline ? "True" : "False"));
        }

        return [.. _components.SelectMany(c => parts.Select(p => new DesignerPropertyEdit(c, _path + "." + p.Part) { Text = p.Text }))];
    }

    /// <summary>OK: the changed parts in one request; the editor closes (the host's error, if any, stays in the designer's status).</summary>
    public async Task OkAsync()
    {
        var edits = Edits();
        _document.CloseFontEditor();
        if (edits.Count > 0)
        {
            await _document.SetPropertiesAsync(edits).ConfigureAwait(true);
        }
    }
}

/// <summary>
/// The String Collection Editor (#68): a string array's items a line each (a text box's Lines), split on any line
/// ending; OK writes the array.
/// </summary>
public sealed class DesignerStringsEditorViewModel : ObservableObject
{
    private readonly WinFormsDesignerDocument _document;
    private readonly IReadOnlyList<string> _components;
    private readonly string _path;
    private string _text;

    internal DesignerStringsEditorViewModel(WinFormsDesignerDocument document, IReadOnlyList<string> components, string path, string context, string text)
    {
        _document = document;
        _components = components;
        _path = path;
        Context = context;
        _text = text;
        OkCommand = new RelayCommand(() => _ = OkAsync());
        CancelCommand = new RelayCommand(document.CloseStringsEditor);
    }

    public string Title => Localizer.Get("msg.winFormsDesigner.stringsEditor", "String Collection Editor");

    public string Context { get; }

    public string Prompt => Localizer.Get("msg.winFormsDesigner.stringsPrompt", "Enter the strings in the collection (one per line):");

    public string Text
    {
        get => _text;
        set => SetField(ref _text, value ?? string.Empty);
    }

    public ICommand OkCommand { get; }

    public ICommand CancelCommand { get; }

    /// <summary>OK: the lines as a <c>string[]</c>, in one request.</summary>
    public async Task OkAsync()
    {
        var items = PropertyText.Lines(_text);
        _document.CloseStringsEditor();
        await _document.SetPropertiesAsync([.. _components.Select(c => new DesignerPropertyEdit(c, _path) { Value = DesignerValue.ArrayOf("System.String", [.. items.Select(DesignerValue.String)]) })]).ConfigureAwait(true);
    }
}

/// <summary>
/// An image of the project's resources file (<c>Properties/Resources.resx</c>): a file it references (ResXFileRef) or
/// bytes it embeds; a new one is a file to import with OK.
/// </summary>
public sealed record DesignerProjectResource(string Name, string? FilePath, string? Base64, bool IsNew = false)
{
    /// <summary>The image's bytes, or null when its file can't be read.</summary>
    public async Task<byte[]?> ReadAsync()
    {
        try
        {
            return FilePath is { } path ? await File.ReadAllBytesAsync(path).ConfigureAwait(false)
                : Base64 is { } base64 ? Convert.FromBase64String(string.Concat(base64.Where(c => !char.IsWhiteSpace(c))))
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// The images of a resources file, in file order: file references of type Bitmap or Icon, and embedded Bitmaps and
    /// Icons (a mimetype); paths in file references are relative to the resources file.
    /// </summary>
    public static IReadOnlyList<DesignerProjectResource> ImagesOf(string resxPath, string text)
    {
        var folder = Path.GetDirectoryName(resxPath)!;
        static bool IsImage(string? type) => type is not null && (type.StartsWith("System.Drawing.Bitmap", StringComparison.Ordinal) || type.StartsWith("System.Drawing.Icon", StringComparison.Ordinal));
        var list = new List<DesignerProjectResource>();
        foreach (var entry in Workbench.CustomTools.ResxFile.Parse(text).Entries)
        {
            if (entry.Type?.StartsWith("System.Resources.ResXFileRef", StringComparison.Ordinal) == true && entry.Value?.Split(';') is [var file, var type, ..] && IsImage(type.Trim()))
            {
                list.Add(new(entry.Name, Path.GetFullPath(Path.Combine(folder, file.Trim().Replace('\\', Path.DirectorySeparatorChar))), null));
            }
            else if (IsImage(entry.Type) && entry.Value is { Length: > 0 } base64)
            {
                list.Add(new(entry.Name, null, base64));
            }
        }

        return list;
    }
}

/// <summary>
/// Select Resource (#68), as the classic IDE's image editor: a local resource (imported into the form's resources, or
/// cleared) or one of the project's resources file (an image already in <c>Properties/Resources.resx</c>, or a file
/// imported into it), with a preview; OK sets the image, as a panel over the surface in the in-window dialog's frame.
/// </summary>
public sealed class DesignerResourcePickerViewModel : ObservableObject
{
    private readonly WinFormsDesignerDocument _document;
    private readonly string _component;
    private readonly string _property;
    private readonly bool _isVisualBasic;
    private bool _isProject;
    private string? _localFile;
    private bool _cleared;
    private DesignerProjectResource? _selectedResource;
    private byte[]? _preview;
    private int _previewVersion;

    internal DesignerResourcePickerViewModel(WinFormsDesignerDocument document, string component, string property, string context, string? resxPath,
        IReadOnlyList<DesignerProjectResource> resources, string? current)
    {
        _document = document;
        _component = component;
        _property = property;
        _isVisualBasic = document.CodePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        Context = context;
        ResxPath = resxPath;
        ProjectResources = new(resources);
        ImportLocalCommand = new RelayCommand(() => _ = ImportLocalAsync(null));
        ClearCommand = new RelayCommand(Clear);
        ImportProjectCommand = new RelayCommand(() => _ = ImportProjectAsync(null), () => HasResourceFile);
        OkCommand = new RelayCommand(() => _ = OkAsync());
        CancelCommand = new RelayCommand(document.CloseResourcePicker);
        if (current is not null && ProjectResources.FirstOrDefault(r => r.Name == current) is { } resource)
        {
            _isProject = true;
            SelectedResource = resource;
        }
    }

    public string Title => Localizer.Get("msg.winFormsDesigner.selectResource", "Select Resource");

    /// <summary>"pictureBox · Image".</summary>
    public string Context { get; }

    /// <summary>The project's resources file, or null when it has none.</summary>
    public string? ResxPath { get; }

    public bool HasResourceFile => ResxPath is not null;

    /// <summary>The project's resources files, as the combo box under Project resource file lists them (D41 panel k): <c>Properties\Resources.resx</c>, or none.</summary>
    public IReadOnlyList<string> ResourceFiles => HasResourceFile ? [ResourceFileName] : [];

    /// <summary>
    /// The project's resources file as the classic IDE names it, from the project's folder: <c>Properties\Resources.resx</c>,
    /// a Visual Basic project's <c>My Project\Resources.resx</c>.
    /// </summary>
    public string ResourceFileName => _isVisualBasic ? "My Project\\Resources.resx" : "Properties\\Resources.resx";

    /// <summary>Why Project resource file is grayed: the project has no resources file.</summary>
    public string NoResourceFileText => Localizer.Format("msg.winFormsDesigner.noProjectResourceFile", "Project resource file: none (add {0} to the project)", ResourceFileName.Replace('\\', '/'));

    /// <summary>The first entry of the project's list: no image (D41 panel k), which OK sets as Clear does.</summary>
    public static DesignerProjectResource NoResource { get; } = new(string.Empty, null, null);

    public bool IsLocal
    {
        get => !_isProject;
        set => IsProject = !value;
    }

    public bool IsProject
    {
        get => _isProject;
        set
        {
            if (SetField(ref _isProject, value && HasResourceFile))
            {
                OnPropertyChanged(nameof(IsLocal));
                _ = UpdatePreviewAsync();
            }
        }
    }

    /// <summary>The file a local resource is imported from, or null.</summary>
    public string? LocalFile
    {
        get => _localFile;
        private set
        {
            if (SetField(ref _localFile, value))
            {
                OnPropertyChanged(nameof(LocalText));
            }
        }
    }

    /// <summary>What the local resource will be: the picked file's name, "(none)" after Clear, else nothing (the current image stays).</summary>
    public string LocalText => _localFile is { } file ? Path.GetFileName(file)
        : _cleared ? Localizer.Get("msg.winFormsDesigner.noImage", "(none)")
        : string.Empty;

    /// <summary>The previewed image's file name, for the caption under the preview ("cart.png · 32 × 32"), or null.</summary>
    public string? PreviewName => _isProject
        ? _selectedResource is { } resource ? resource.FilePath is { } path ? Path.GetFileName(path) : resource.Name : null
        : _localFile is { } file ? Path.GetFileName(file) : null;

    public ObservableCollection<DesignerProjectResource> ProjectResources { get; }

    public DesignerProjectResource? SelectedResource
    {
        get => _selectedResource;
        set
        {
            if (SetField(ref _selectedResource, value))
            {
                _ = UpdatePreviewAsync();
            }
        }
    }

    /// <summary>The chosen image's bytes for the preview, or null.</summary>
    public byte[]? Preview
    {
        get => _preview;
        private set => SetField(ref _preview, value);
    }

    public ICommand ImportLocalCommand { get; }

    public ICommand ClearCommand { get; }

    public ICommand ImportProjectCommand { get; }

    public ICommand OkCommand { get; }

    public ICommand CancelCommand { get; }

    private async Task UpdatePreviewAsync()
    {
        var version = ++_previewVersion;
        byte[]? bytes = null;
        if (_isProject && _selectedResource is { } resource)
        {
            bytes = await resource.ReadAsync().ConfigureAwait(true);
        }
        else if (!_isProject && _localFile is { } file)
        {
            bytes = await new DesignerProjectResource(string.Empty, file, null).ReadAsync().ConfigureAwait(true);
        }

        if (version == _previewVersion)
        {
            Preview = bytes;
            OnPropertyChanged(nameof(PreviewName));
        }
    }

    private Task<string?> PickAsync() =>
        _document.Shell.Window is { } window
            ? window.PickFileAsync(Localizer.Get("msg.winFormsDesigner.pickImage", "Import an Image"), Localizer.Get("msg.winFormsDesigner.images", "Images"), ["*.png", "*.jpg", "*.jpeg", "*.gif", "*.bmp", "*.ico"])
            : Task.FromResult<string?>(null);

    /// <summary>Local resource's Import…: the image file (picked when <paramref name="path"/> is null) for the form's resources.</summary>
    public async Task ImportLocalAsync(string? path)
    {
        path ??= await PickAsync().ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        IsProject = false;
        _cleared = false;
        LocalFile = path;
        await UpdatePreviewAsync().ConfigureAwait(true);
    }

    /// <summary>Local resource's Clear: OK sets no image.</summary>
    public void Clear()
    {
        IsProject = false;
        _cleared = true;
        LocalFile = null;
        OnPropertyChanged(nameof(LocalText));
        _ = UpdatePreviewAsync();
    }

    /// <summary>The project resource file's Import…: the image file (picked when null) is added to the list, and copied into the project with OK.</summary>
    public async Task ImportProjectAsync(string? path)
    {
        if (!HasResourceFile)
        {
            return;
        }

        path ??= await PickAsync().ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        var resource = new DesignerProjectResource(WinFormsDesignerDocument.ResourceNameOf(path), path, null, IsNew: true);
        if (ProjectResources.FirstOrDefault(r => r.Name == resource.Name) is { } existing)
        {
            ProjectResources.Remove(existing);
        }

        ProjectResources.Add(resource);
        IsProject = true;
        SelectedResource = resource;
    }

    /// <summary>OK: the image chosen, as one change; nothing when nothing was chosen.</summary>
    public async Task OkAsync()
    {
        _document.CloseResourcePicker();
        if (_isProject && _selectedResource is { IsNew: true, FilePath: { } file })
        {
            await _document.ImportImageAsync(_component, _property, file, toProject: true).ConfigureAwait(true);
        }
        else if (_isProject && _selectedResource is { } resource && await resource.ReadAsync().ConfigureAwait(true) is { } bytes)
        {
            await _document.UseProjectResourceAsync(_component, _property, resource.Name, bytes).ConfigureAwait(true);
        }
        else if (!_isProject && _localFile is { } local)
        {
            await _document.ImportImageAsync(_component, _property, local, toProject: false).ConfigureAwait(true);
        }
        else if (!_isProject && _cleared || _isProject && _selectedResource is null)
        {
            // Clear, or the project list's (none): no image.
            await _document.SetPropertyAsync([_component], _property, null).ConfigureAwait(true);
        }
    }
}
