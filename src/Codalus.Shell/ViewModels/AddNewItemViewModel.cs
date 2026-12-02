using System.Collections.ObjectModel;
using System.Windows.Input;
using Codalus.Projects.Protocol;
using Codalus.Shell.Infrastructure;
using Codalus.Workbench.Localization;
using Codalus.Workbench.Projects;

namespace Codalus.Shell.ViewModels;

/// <summary>A template in Add New Item's list.</summary>
public sealed class ItemTemplateRowViewModel(ItemTemplate template)
{
    public ItemTemplate Template { get; } = template;

    public string Name => Template.Name;

    public string Description => Template.Description;

    public string Category => Template.Category;

    public string Detail => Template.Source == ItemTemplateSource.BuiltIn
        ? (Template.Languages.Count > 0 ? Localizer.Format("msg.addNewItem.builtInLanguages", "Built in · {0}", string.Join(", ", Template.Languages)) : Localizer.Get("msg.addNewItem.builtIn", "Built in"))
        : "dotnet new " + Template.ShortName + (Template.Languages.Count > 0 ? " · " + string.Join(", ", Template.Languages) : string.Empty);

    public string Icon => Template.Extension switch
    {
        ".cs" or ".vb" or ".fs" or ".js" or ".ts" or ".html" or ".css" or ".xaml" => "file-code",
        ".json" or ".xml" or ".resx" => "file-data",
        _ => Template.Source == ItemTemplateSource.DotnetNew ? "package" : "file",
    };

    public string AccessibleName => $"{Name}, {Detail}";
}

/// <summary>
/// Add New Item (ADR 0033): the item templates for a project's language and kind (the built-in set and <c>dotnet new</c>'s),
/// with search, categories and a preview. A built-in template is generated here and created through the build host's
/// file operations; a <c>dotnet new</c> template is run by the build host (trusted solutions only).
/// </summary>
public sealed class AddNewItemViewModel : ObservableObject, ILoadable
{
    /// <summary>The category that shows every template (the translated text, shown and compared).</summary>
    public static string AllCategories => Localizer.Get("msg.addNewItem.all", "All");

    private readonly ShellHost _shell;
    private readonly List<ItemTemplate> _all = [];
    private ItemTemplateProject _kind;
    private string _rootNamespace;
    private bool _fileScoped = true;
    private string _search = string.Empty;
    private string _category = AllCategories;
    private bool _showAll;
    private ItemTemplateRowViewModel? _selected;
    private string _name = string.Empty;
    private bool _nameEdited;
    private string? _error;
    private bool _isLoading;
    private bool _isAdding;

    public AddNewItemViewModel(ShellHost shell, string project, string folder)
    {
        _shell = shell;
        Project = project;
        Folder = folder;
        _kind = new ItemTemplateProject(ItemTemplateProject.LanguageOf(project));
        _rootNamespace = Path.GetFileNameWithoutExtension(project);
        AddCommand = new RelayCommand(() => _ = AddAsync(), () => CanAdd);
        CancelCommand = new RelayCommand(() => Closed?.Invoke(this, EventArgs.Empty));
        Categories.Add(AllCategories);
        _all.AddRange(ItemTemplates.BuiltIn);
        ApplyFilter();
    }

    public string Project { get; }

    /// <summary>The folder the new item goes into.</summary>
    public string Folder { get; }

    public string Title => Localizer.Format("msg.addNewItem.title", "Add New Item: {0}", Path.GetFileNameWithoutExtension(Project));

    public string Location => Path.GetRelativePath(Path.GetDirectoryName(Project)!, Folder) is "." ? Path.GetFileNameWithoutExtension(Project) : Path.GetFileNameWithoutExtension(Project) + Path.DirectorySeparatorChar + Path.GetRelativePath(Path.GetDirectoryName(Project)!, Folder);

    public ObservableCollection<string> Categories { get; } = [];

    public ObservableCollection<ItemTemplateRowViewModel> Templates { get; } = [];

    public ICommand AddCommand { get; }

    public ICommand CancelCommand { get; }

    /// <summary>The document should close (Add finished, or Cancel).</summary>
    public event EventHandler? Closed;

    /// <summary>The file a successful Add created (and opened).</summary>
    public string? Created { get; private set; }

    public string Search
    {
        get => _search;
        set
        {
            if (SetField(ref _search, value ?? string.Empty))
            {
                ApplyFilter();
            }
        }
    }

    public string SelectedCategory
    {
        get => _category;
        set
        {
            if (SetField(ref _category, value ?? AllCategories))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Lifts the filter by project kind (Web templates in a class library…).</summary>
    public bool ShowAll
    {
        get => _showAll;
        set
        {
            if (SetField(ref _showAll, value))
            {
                ApplyFilter();
            }
        }
    }

    public ItemTemplateRowViewModel? Selected
    {
        get => _selected;
        set
        {
            if (SetField(ref _selected, value))
            {
                if (!_nameEdited && value is not null)
                {
                    _name = Unique(value.Template.FileName(value.Template.DefaultName));
                    OnPropertyChanged(nameof(Name));
                }

                OnPropertyChanged(nameof(Preview));
                OnPropertyChanged(nameof(PreviewTitle));
                Validate();
            }
        }
    }

    /// <summary>The new file's name (the template's extension is added when it isn't typed).</summary>
    public string Name
    {
        get => _name;
        set
        {
            if (SetField(ref _name, value ?? string.Empty))
            {
                _nameEdited = true;
                OnPropertyChanged(nameof(Preview));
                Validate();
            }
        }
    }

    public string PreviewTitle => _selected?.Name ?? string.Empty;

    /// <summary>
    /// The language of the new file, which colors the preview as the editor will (M34h), or null for what
    /// <c>dotnet new</c> will be asked to do.
    /// </summary>
    public string? PreviewLanguage =>
        _selected?.Template is { Content: not null } template
            ? _shell.Languages.LanguageIdOf(Path.Combine(Folder, template.FileName(_name.Trim().Length > 0 ? _name.Trim() : template.DefaultName)))
            : null;

    /// <summary>The editor's services and font, for the preview's colors (M34h).</summary>
    public Editor.IEditorServices Services => _shell;

    public Infrastructure.EditorFont Font => _shell.EditorFont;

    /// <summary>What the item will be: a built-in template's content, or what <c>dotnet new</c> will be asked to do.</summary>
    public string Preview
    {
        get
        {
            if (_selected?.Template is not { } template)
            {
                return string.Empty;
            }

            if (template.Content is { } content)
            {
                var file = template.FileName(_name.Trim().Length > 0 ? _name.Trim() : template.DefaultName);
                var context = new ItemTemplateContext(Path.GetFileNameWithoutExtension(file), Namespace, _fileScoped);
                return string.Concat(template.Companions.Zip(template.CompanionNames(file)).Select(c => $"\n// {c.Second}\n\n{c.First.Content(context)}").Prepend(content(context)));
            }

            return Localizer.Format("msg.addNewItem.dotnetNewPreview", "{0}\n\nRuns: dotnet new {1} --name {2} --output {3}\n\nLanguages: {4}\nTags: {5}",
                template.Description,
                template.ShortName,
                Path.GetFileNameWithoutExtension(_name.Trim()),
                Location,
                template.Languages.Count > 0 ? string.Join(", ", template.Languages) : Localizer.Get("msg.addNewItem.anyLanguage", "any"),
                string.Join(", ", template.Tags));
        }
    }

    private string Namespace => ItemTemplates.NamespaceFor(_rootNamespace, Path.GetDirectoryName(Project)!, Folder);

    public string? Error
    {
        get => _error;
        private set
        {
            if (SetField(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
                ((RelayCommand)AddCommand).RaiseCanExecuteChanged();
            }
        }
    }

    public bool HasError => _error is not null;

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetField(ref _isLoading, value);
    }

    private bool CanAdd => _selected is not null && _error is null && _name.Trim().Length > 0 && !_isAdding;

    /// <summary>The project's kind (from its properties) and the <c>dotnet new</c> templates, which arrive after the built-in ones.</summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            if (_shell.Solutions.Solution is { Trusted: true } && _shell.Solutions.Projects.GetValueOrDefault(Project) is { State: ProjectStates.Loaded } info)
            {
                try
                {
                    var properties = await _shell.ProjectManagement.GetPropertiesAsync(Project, ["UsingMicrosoftNETSdkWeb", "UsingMicrosoftNETSdkRazor", "UseMaui", "UseWPF", "UseWindowsForms", "UseWinUI", "IsTestProject", "RootNamespace"], null, CancellationToken.None).ConfigureAwait(true);
                    bool True(string name) => string.Equals(properties.Properties.FirstOrDefault(p => p.Name == name)?.Value, "true", StringComparison.OrdinalIgnoreCase);
                    var frameworks = info.TargetFrameworks;
                    _kind = new ItemTemplateProject(
                        ItemTemplateProject.LanguageOf(Project),
                        IsWeb: True("UsingMicrosoftNETSdkWeb") || True("UsingMicrosoftNETSdkRazor"),
                        IsMaui: True("UseMaui"),
                        IsTest: True("IsTestProject") || info.IsTestProject,
                        IsWpf: True("UseWPF"),
                        IsWinForms: True("UseWindowsForms"),
                        IsWinUI: True("UseWinUI"),
                        IsMobile: frameworks.Any(f => f.Contains("-android", StringComparison.OrdinalIgnoreCase) || f.Contains("-ios", StringComparison.OrdinalIgnoreCase) || f.Contains("-maccatalyst", StringComparison.OrdinalIgnoreCase)));
                    _rootNamespace = properties.Properties.FirstOrDefault(p => p.Name == "RootNamespace")?.Value is { Length: > 0 } ns ? ns : _rootNamespace;
                    _fileScoped = ItemTemplates.SupportsFileScopedNamespaces(frameworks);
                }
                catch (Exception ex) when (PackageManagerViewModel.IsExpected(ex))
                {
                    // The built-in templates work without the project's kind.
                }
            }

            ApplyFilter();
            var dotnetNew = await _shell.Templates.ItemTemplatesAsync(CancellationToken.None).ConfigureAwait(true);
            _all.Clear();
            _all.AddRange(ItemTemplates.Merge(dotnetNew));
            ApplyFilter();
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void ApplyFilter()
    {
        var selected = _selected?.Template.Id;
        var search = _search.Trim();
        var visible = _all.Where(t => _showAll || ItemTemplates.AppliesTo(t, _kind)).ToList();
        var categories = visible.Select(t => t.Category).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        foreach (var stale in Categories.Skip(1).Where(c => !categories.Contains(c)).ToList())
        {
            Categories.Remove(stale);
        }

        foreach (var category in categories.Where(c => !Categories.Contains(c)))
        {
            Categories.Add(category);
        }

        if (!Categories.Contains(_category))
        {
            _category = AllCategories;
            OnPropertyChanged(nameof(SelectedCategory));
        }

        Templates.Clear();
        foreach (var template in visible.Where(t => (_category == AllCategories || t.Category == _category)
                                                    && (search.Length == 0 || t.Name.Contains(search, StringComparison.OrdinalIgnoreCase) || t.ShortName.Contains(search, StringComparison.OrdinalIgnoreCase) || t.Description.Contains(search, StringComparison.OrdinalIgnoreCase))))
        {
            Templates.Add(new ItemTemplateRowViewModel(template));
        }

        Selected = Templates.FirstOrDefault(t => t.Template.Id == selected) ?? Templates.FirstOrDefault();
    }

    /// <summary>A default name that isn't taken in the folder (Class1.cs, Class2.cs…).</summary>
    private string Unique(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        var extension = Path.GetExtension(fileName);
        var candidate = fileName;
        for (var i = 2; File.Exists(Path.Combine(Folder, candidate)); i++)
        {
            candidate = stem + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + extension;
        }

        return candidate;
    }

    private void Validate()
    {
        var name = _name.Trim();
        Error = _selected is null ? null
            : name.Length == 0 ? Localizer.Get("msg.addNewItem.enterAName", "Enter a name.")
            : name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['/', '\\']) >= 0 ? Localizer.Get("msg.addNewItem.invalidCharacters", "The name contains characters that aren't allowed in file names.")
            : File.Exists(Path.Combine(Folder, _selected.Template.FileName(name))) ? Localizer.Format("msg.addNewItem.alreadyExists", "'{0}' already exists here.", _selected.Template.FileName(name))
            : _selected.Template.CompanionNames(_selected.Template.FileName(name)).FirstOrDefault(c => File.Exists(Path.Combine(Folder, c))) is { } companion ? Localizer.Format("msg.addNewItem.alreadyExists", "'{0}' already exists here.", companion)
            : _selected.Template.Source == ItemTemplateSource.DotnetNew && _shell.Solutions.Solution is not { Trusted: true } ? Localizer.Get("msg.addNewItem.dotnetNewTrustedOnly", "dotnet new templates run only in trusted folders.")
            : null;
    }

    /// <summary>F#'s compile order (M36): the file the new one goes after (or, with After false, before).</summary>
    public (string Target, bool After)? Placement { get; set; }

    /// <summary>Creates the item and opens it. Returns the created file, or null (the error says why).</summary>
    public async Task<string?> AddAsync()
    {
        if (_selected?.Template is not { } template || !CanAdd)
        {
            return null;
        }

        _isAdding = true;
        ((RelayCommand)AddCommand).RaiseCanExecuteChanged();
        try
        {
            var fileName = template.FileName(_name.Trim());
            var stem = Path.GetFileNameWithoutExtension(fileName) is { Length: > 0 } baseName ? baseName : fileName.TrimStart('.'); // .editorconfig
            string? created;
            if (template.Content is { } content)
            {
                var path = Path.Combine(Folder, fileName);
                var context = new ItemTemplateContext(ItemTemplates.Identifier(stem), Namespace, _fileScoped);
                await _shell.Solutions.CreateFileAsync(path, content(context), CancellationToken.None).ConfigureAwait(true);
                created = path;

                // A WPF window's code-behind, a form's Designer.cs (M40a): nested under the main file by their names.
                foreach (var (companion, companionName) in template.Companions.Zip(template.CompanionNames(fileName)))
                {
                    await _shell.Solutions.CreateFileAsync(Path.Combine(Folder, companionName), companion.Content(context), CancellationToken.None).ConfigureAwait(true);
                }
                if ((template.ItemType is not null || template.Metadata is { Count: > 0 }) && _shell.Solutions.Solution is { Trusted: true })
                {
                    var metadata = template.Metadata?.ToDictionary(m => m.Key, m => (string?)m.Value.Replace("{name}", stem, StringComparison.Ordinal));
                    await _shell.ProjectItems.SetAsync(Project, path, template.ItemType, metadata, CancellationToken.None).ConfigureAwait(true);
                }
            }
            else
            {
                var result = await _shell.ProjectItems.InstantiateAsync(new InstantiateTemplateParams(template.ShortName, stem, Folder, Project, template.Languages.Count > 1 ? _kind.Language : null), CancellationToken.None).ConfigureAwait(true);
                created = result.CreatedPaths.FirstOrDefault(p => Path.GetFileNameWithoutExtension(p).Equals(stem, StringComparison.OrdinalIgnoreCase)) ?? result.CreatedPaths.FirstOrDefault();
                if (created is null)
                {
                    Error = Localizer.Format("msg.addNewItem.createdNoFile", "dotnet new {0} created no file.", template.ShortName);
                    return null;
                }
            }

            if (Placement is { } placement && SolutionTree.IsOrdered(Project))
            {
                await _shell.ProjectItems.MoveAsync(Project, created, placement.Target, placement.After, CancellationToken.None).ConfigureAwait(true);
            }

            Created = created;
            _shell.Explorer.RevealWhenAvailable("f:" + created);
            await _shell.OpenFileAsync(created).ConfigureAwait(true);
            Closed?.Invoke(this, EventArgs.Empty);
            return created;
        }
        catch (Exception ex) when (PackageManagerViewModel.IsExpected(ex))
        {
            Error = ex.Message;
            return null;
        }
        finally
        {
            _isAdding = false;
            ((RelayCommand)AddCommand).RaiseCanExecuteChanged();
        }
    }
}
