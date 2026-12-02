using Codalus.Workbench.Localization;

namespace Codalus.Workbench.Web;

/// <summary>What runs a scaffolder (ADR 0041).</summary>
public enum ScaffoldEngine
{
    /// <summary>An item template of the SDK (<c>dotnet new apicontroller</c>…): no tool needed.</summary>
    DotnetNew,

    /// <summary>The user's <c>dotnet aspnet-codegenerator</c>, in the build host.</summary>
    CodeGenerator,

    /// <summary>A file the IDE writes itself (an empty minimal API endpoint group).</summary>
    BuiltIn,
}

public enum ScaffoldParameterKind
{
    /// <summary>A C# identifier (a class name).</summary>
    Name,
    Text,

    /// <summary>A model class, offered from the DbContexts' entity types.</summary>
    Model,

    /// <summary>A DbContext, offered from the project's contexts; a new name makes the generator create one.</summary>
    DbContext,
    Bool,
    Choice,

    /// <summary>A folder relative to the project.</summary>
    Folder,

    /// <summary>The database provider for a context the generator creates (<c>-dbProvider</c>).</summary>
    DbProvider,
}

/// <summary>
/// One field of a scaffolder's dialog. <see cref="Option"/> is the command-line option that carries it (<c>-m</c>);
/// null with <see cref="Positional"/> makes it an argument in order; a <see cref="ScaffoldParameterKind.Bool"/> adds its
/// option when true.
/// </summary>
public sealed record ScaffoldParameter(
    string Id,
    string Label,
    ScaffoldParameterKind Kind,
    string? Default = null,
    bool Required = false,
    string? Option = null,
    IReadOnlyList<string>? Choices = null,
    string? Description = null,
    bool Positional = false);

/// <summary>
/// A scaffolder of the "Add New Scaffolded Item" dialog. <see cref="Command"/> is the template's short name
/// (<see cref="ScaffoldEngine.DotnetNew"/>) or the generator (<see cref="ScaffoldEngine.CodeGenerator"/>);
/// <see cref="Fixed"/> arguments always follow it.
/// </summary>
public sealed record Scaffolder(
    string Id,
    string Category,
    string Name,
    string Description,
    ScaffoldEngine Engine,
    string Command,
    IReadOnlyList<ScaffoldParameter> Parameters,
    IReadOnlyList<string>? Fixed = null)
{
    public bool UsesEntityFramework => Parameters.Any(p => p.Kind == ScaffoldParameterKind.DbContext);
}

/// <summary>What running a scaffolder means: the template or generator, its arguments, and the output folder.</summary>
public sealed record ScaffoldPlan(Scaffolder Scaffolder, string Command, IReadOnlyList<string> Arguments, string? Name, string? Folder);

/// <summary>
/// The scaffolders (ADR 0041), the classic IDE's "Add New Scaffolded Item" set: empty items through the SDK's item
/// templates, the Entity Framework ones (controllers, views, Razor Pages, Blazor CRUD, minimal APIs) and Identity through
/// <c>dotnet-aspnet-codegenerator</c>. The dialog is generated from each one's <see cref="Scaffolder.Parameters"/>.
/// </summary>
public static class Scaffolders
{
    public const string Api = "API";
    public const string Mvc = "MVC";
    public const string RazorPages = "Razor Pages";
    public const string Blazor = "Blazor";
    public const string MinimalApi = "Minimal API";
    public const string Identity = "Identity";

    public static IReadOnlyList<string> Categories { get; } = [Api, Mvc, RazorPages, Blazor, MinimalApi, Identity];

    /// <summary>The <c>-dbProvider</c> values the code generator knows.</summary>
    public static IReadOnlyList<string> DbProviders { get; } = ["sqlserver", "sqlite", "postgres", "cosmos"];

    private static ScaffoldParameter Model(bool required = true) => new("model", Localizer.Get("msg.scaffolders.modelClass", "Model class"), ScaffoldParameterKind.Model, Required: required, Option: "-m", Description: Localizer.Get("msg.scaffolders.modelDescription", "The entity type the pages or actions work on."));

    private static ScaffoldParameter Context(string? defaultName = null) => new("dbContext", Localizer.Get("msg.scaffolders.dbContextClass", "DbContext class"), ScaffoldParameterKind.DbContext, defaultName, Required: true, Option: "-dc", Description: Localizer.Get("msg.scaffolders.dbContextDescription", "An existing context, or a new name to create one."));

    private static ScaffoldParameter Provider() => new("dbProvider", Localizer.Get("msg.scaffolders.databaseProvider", "Database provider"), ScaffoldParameterKind.DbProvider, Option: "-dbProvider", Choices: DbProviders, Description: Localizer.Get("msg.scaffolders.dbProviderDescription", "The provider of a context the generator creates, and of the existing one."));

    private static ScaffoldParameter Folder(string folder, string option = "-outDir") => new("folder", Localizer.Get("msg.scaffolders.folder", "Folder"), ScaffoldParameterKind.Folder, folder, Option: option);

    private static ScaffoldParameter Layout() => new("defaultLayout", Localizer.Get("msg.scaffolders.useTheDefaultLayout", "Use the default layout"), ScaffoldParameterKind.Bool, "true", Option: "-udl");

    private static ScaffoldParameter Scripts() => new("scripts", Localizer.Get("msg.scaffolders.referenceScriptLibraries", "Reference script libraries"), ScaffoldParameterKind.Bool, "false", Option: "-scripts");

    public static IReadOnlyList<Scaffolder> All { get; } =
    [
        // API
        new("api.empty", Api, Localizer.Get("msg.scaffolders.apiEmpty.name", "API Controller - Empty"), Localizer.Get("msg.scaffolders.apiEmpty.description", "An empty API controller."), ScaffoldEngine.DotnetNew, "apicontroller",
            [new("name", Localizer.Get("msg.scaffolders.controllerName", "Controller name"), ScaffoldParameterKind.Name, "ValuesController", Required: true), Folder("Controllers")]),
        new("api.actions", Api, Localizer.Get("msg.scaffolders.apiActions.name", "API Controller with read/write actions"), Localizer.Get("msg.scaffolders.apiActions.description", "An API controller with GET, POST, PUT and DELETE actions to fill in."), ScaffoldEngine.DotnetNew, "apicontroller",
            [new("name", Localizer.Get("msg.scaffolders.controllerName", "Controller name"), ScaffoldParameterKind.Name, "ValuesController", Required: true), Folder("Controllers")], ["--actions"]),
        new("api.ef", Api, Localizer.Get("msg.scaffolders.apiEf.name", "API Controller with actions, using Entity Framework"), Localizer.Get("msg.scaffolders.apiEf.description", "An API controller whose actions read and write a model through a DbContext."), ScaffoldEngine.CodeGenerator, "controller",
            [Model(), Context(), new("name", Localizer.Get("msg.scaffolders.controllerName", "Controller name"), ScaffoldParameterKind.Name, Option: "-name", Description: Localizer.Get("msg.scaffolders.controllerNameDescription", "Default: the model's name in the plural + Controller.")), Folder("Controllers"), Provider()], ["-api"]),

        // MVC
        new("mvc.empty", Mvc, Localizer.Get("msg.scaffolders.mvcEmpty.name", "MVC Controller - Empty"), Localizer.Get("msg.scaffolders.mvcEmpty.description", "An empty MVC controller."), ScaffoldEngine.DotnetNew, "mvccontroller",
            [new("name", Localizer.Get("msg.scaffolders.controllerName", "Controller name"), ScaffoldParameterKind.Name, "HomeController", Required: true), Folder("Controllers")]),
        new("mvc.actions", Mvc, Localizer.Get("msg.scaffolders.mvcActions.name", "MVC Controller with read/write actions"), Localizer.Get("msg.scaffolders.mvcActions.description", "An MVC controller with Index, Details, Create, Edit and Delete actions to fill in."), ScaffoldEngine.DotnetNew, "mvccontroller",
            [new("name", Localizer.Get("msg.scaffolders.controllerName", "Controller name"), ScaffoldParameterKind.Name, "HomeController", Required: true), Folder("Controllers")], ["--actions"]),
        new("mvc.ef", Mvc, Localizer.Get("msg.scaffolders.mvcEf.name", "MVC Controller with views, using Entity Framework"), Localizer.Get("msg.scaffolders.mvcEf.description", "A controller and its Index, Details, Create, Edit and Delete views for a model."), ScaffoldEngine.CodeGenerator, "controller",
            [Model(), Context(), new("name", Localizer.Get("msg.scaffolders.controllerName", "Controller name"), ScaffoldParameterKind.Name, Option: "-name", Description: Localizer.Get("msg.scaffolders.controllerNameDescription", "Default: the model's name in the plural + Controller.")), Folder("Controllers"), Layout(), Scripts(), Provider()]),
        new("mvc.view.empty", Mvc, Localizer.Get("msg.scaffolders.mvcViewEmpty.name", "Razor View - Empty"), Localizer.Get("msg.scaffolders.mvcViewEmpty.description", "An empty Razor view."), ScaffoldEngine.DotnetNew, "view",
            [new("name", Localizer.Get("msg.scaffolders.viewName", "View name"), ScaffoldParameterKind.Name, "Index", Required: true), Folder("Views/Home")]),
        new("mvc.view", Mvc, Localizer.Get("msg.scaffolders.mvcView.name", "Razor View"), Localizer.Get("msg.scaffolders.mvcView.description", "A view from a template (Create, Edit, Delete, Details, List) for a model."), ScaffoldEngine.CodeGenerator, "view",
            [
                new("name", Localizer.Get("msg.scaffolders.viewName", "View name"), ScaffoldParameterKind.Name, "Index", Required: true, Positional: true),
                new("template", Localizer.Get("msg.scaffolders.template", "Template"), ScaffoldParameterKind.Choice, "List", Required: true, Choices: ["Empty", "Create", "Edit", "Delete", "Details", "List"], Positional: true),
                Model(required: false),
                new("dbContext", Localizer.Get("msg.scaffolders.dbContextClass", "DbContext class"), ScaffoldParameterKind.DbContext, Option: "-dc"),
                Folder("Views/Home"),
                Layout(),
                new("partial", Localizer.Get("msg.scaffolders.createAsAPartialView", "Create as a partial view"), ScaffoldParameterKind.Bool, "false", Option: "-partial"),
                Scripts(),
            ]),

        // Razor Pages
        new("pages.empty", RazorPages, Localizer.Get("msg.scaffolders.pagesEmpty.name", "Razor Page - Empty"), Localizer.Get("msg.scaffolders.pagesEmpty.description", "An empty Razor Page with its page model."), ScaffoldEngine.DotnetNew, "page",
            [new("name", Localizer.Get("msg.scaffolders.pageName", "Page name"), ScaffoldParameterKind.Name, "Index", Required: true), Folder("Pages"), new("noPageModel", Localizer.Get("msg.scaffolders.withoutAPageModel", "Without a page model"), ScaffoldParameterKind.Bool, "false", Option: "--no-pagemodel")]),
        new("pages.ef", RazorPages, Localizer.Get("msg.scaffolders.pagesEf.name", "Razor Pages using Entity Framework (CRUD)"), Localizer.Get("msg.scaffolders.pagesEf.description", "Create, Delete, Details, Edit and List pages for a model, or one of them."), ScaffoldEngine.CodeGenerator, "razorpage",
            [
                new("name", Localizer.Get("msg.scaffolders.pageName", "Page name"), ScaffoldParameterKind.Name, "Index", Positional: true, Description: Localizer.Get("msg.scaffolders.forASinglePage", "For a single page.")),
                new("template", Localizer.Get("msg.scaffolders.template", "Template"), ScaffoldParameterKind.Choice, "CRUD", Required: true, Choices: ["CRUD", "Create", "Edit", "Delete", "Details", "List", "Empty"], Positional: true),
                Model(),
                Context(),
                Folder("Pages"),
                Layout(),
                Scripts(),
                Provider(),
            ]),

        // Blazor
        new("blazor.component", Blazor, Localizer.Get("msg.scaffolders.blazorComponent.name", "Razor Component"), Localizer.Get("msg.scaffolders.blazorComponent.description", "An empty Razor component."), ScaffoldEngine.DotnetNew, "razorcomponent",
            [new("name", Localizer.Get("msg.scaffolders.componentName", "Component name"), ScaffoldParameterKind.Name, "Component", Required: true), Folder("Components/Pages")]),
        new("blazor.crud", Blazor, Localizer.Get("msg.scaffolders.blazorCrud.name", "Razor Components using Entity Framework (CRUD)"), Localizer.Get("msg.scaffolders.blazorCrud.description", "Blazor Create, Delete, Details, Edit and Index pages for a model, or one of them."), ScaffoldEngine.CodeGenerator, "blazor",
            [
                new("template", Localizer.Get("msg.scaffolders.template", "Template"), ScaffoldParameterKind.Choice, "CRUD", Required: true, Choices: ["CRUD", "Create", "Delete", "Details", "Edit", "Index"], Positional: true),
                Model(),
                Context(),
                Folder("Components/Pages"),
                Provider(),
            ]),

        // Minimal API
        new("minimal.empty", MinimalApi, Localizer.Get("msg.scaffolders.minimalEmpty.name", "Minimal API Endpoints - Empty"), Localizer.Get("msg.scaffolders.minimalEmpty.description", "A static class that maps a group of endpoints, to call from Program.cs."), ScaffoldEngine.BuiltIn, "endpoints",
            [new("name", Localizer.Get("msg.scaffolders.className", "Class name"), ScaffoldParameterKind.Name, "TodoEndpoints", Required: true), new("route", Localizer.Get("msg.scaffolders.routePrefix", "Route prefix"), ScaffoldParameterKind.Text, "/api/todos", Required: true), Folder("Endpoints")]),
        new("minimal.ef", MinimalApi, Localizer.Get("msg.scaffolders.minimalEf.name", "Minimal API Endpoints using Entity Framework"), Localizer.Get("msg.scaffolders.minimalEf.description", "CRUD endpoints for a model, mapped in Program.cs."), ScaffoldEngine.CodeGenerator, "minimalapi",
            [
                Model(),
                Context(),
                new("name", Localizer.Get("msg.scaffolders.endpointsClass", "Endpoints class"), ScaffoldParameterKind.Name, Option: "-e", Description: Localizer.Get("msg.scaffolders.endpointsClassDescription", "Default: the model's name + Endpoints.")),
                Folder("Endpoints"),
                new("openApi", Localizer.Get("msg.scaffolders.enableOpenApi", "Enable OpenAPI (needs Microsoft.AspNetCore.OpenApi)"), ScaffoldParameterKind.Bool, "false", Option: "-o"),
                new("noTypedResults", Localizer.Get("msg.scaffolders.dontUseTypedResults", "Don't use TypedResults"), ScaffoldParameterKind.Bool, "false", Option: "-ntr"),
                Provider(),
            ]),

        // Identity
        new("identity", Identity, "Identity", Localizer.Get("msg.scaffolders.identity.description", "ASP.NET Core Identity's pages (all, or a list), its DbContext and user class."), ScaffoldEngine.CodeGenerator, "identity",
            [
                Context("ApplicationDbContext"),
                new("user", Localizer.Get("msg.scaffolders.userClass", "User class"), ScaffoldParameterKind.Name, Option: "-u", Description: Localizer.Get("msg.scaffolders.userClassDescription", "A class deriving from IdentityUser; empty: IdentityUser.")),
                new("files", Localizer.Get("msg.scaffolders.filesToOverride", "Files to override"), ScaffoldParameterKind.Text, Option: "-fi", Description: Localizer.Get("msg.scaffolders.filesToOverrideDescription", "Semicolon-separated (Account.Login;Account.Register); empty: all of them.")),
                new("defaultUi", Localizer.Get("msg.scaffolders.useTheDefaultUi", "Use the default UI (no pages; only the context and the user)"), ScaffoldParameterKind.Bool, "false", Option: "-udui"),
                new("force", Localizer.Get("msg.scaffolders.overwriteExistingFiles", "Overwrite existing files"), ScaffoldParameterKind.Bool, "false", Option: "-f"),
                Provider(),
            ]),
    ];

    public static Scaffolder? Find(string id) => All.FirstOrDefault(s => s.Id == id);

    /// <summary>The <c>-dbProvider</c> value for an EF Core provider package, or null.</summary>
    public static string? DbProviderFor(IEnumerable<string> providerPackages)
    {
        foreach (var package in providerPackages)
        {
            switch (package)
            {
                case "Microsoft.EntityFrameworkCore.Sqlite": return "sqlite";
                case "Microsoft.EntityFrameworkCore.SqlServer": return "sqlserver";
                case "Npgsql.EntityFrameworkCore.PostgreSQL": return "postgres";
                case "Microsoft.EntityFrameworkCore.Cosmos": return "cosmos";
            }
        }

        return null;
    }

    /// <summary>Checks the values; returns the first problem, or null.</summary>
    public static string? Validate(Scaffolder scaffolder, IReadOnlyDictionary<string, string?> values)
    {
        foreach (var parameter in scaffolder.Parameters)
        {
            var value = Value(values, parameter);
            if (parameter.Required && value.Length == 0 && !SkippedPositional(scaffolder, parameter, values))
            {
                return Localizer.Format("msg.scaffolders.isRequired", "{0} is required.", parameter.Label);
            }

            if (value.Length > 0 && parameter.Kind is ScaffoldParameterKind.Name or ScaffoldParameterKind.Model or ScaffoldParameterKind.DbContext && !IsTypeName(value))
            {
                return Localizer.Format("msg.scaffolders.notATypeName", "{0}: '{1}' isn't a C# type name.", parameter.Label, value);
            }

            if (value.Length > 0 && parameter.Kind == ScaffoldParameterKind.Folder && (Path.IsPathRooted(value) || value.Split('/', '\\').Contains("..")))
            {
                return Localizer.Format("msg.scaffolders.mustBeAFolderInsideTheProject", "{0} must be a folder inside the project.", parameter.Label);
            }

            if (value.Length > 0 && parameter.Choices is { } choices && parameter.Kind != ScaffoldParameterKind.Text && !choices.Contains(value, StringComparer.Ordinal))
            {
                return Localizer.Format("msg.scaffolders.isOneOf", "{0} is one of {1}.", parameter.Label, string.Join(", ", choices));
            }
        }

        if (scaffolder.Id == "mvc.view" && Value(values, scaffolder.Parameters.First(p => p.Id == "template")) != "Empty" && Value(values, "model").Length == 0)
        {
            return Localizer.Get("msg.scaffolders.viewNeedsAModelClass", "A view from a template needs a model class.");
        }

        return null;
    }

    /// <summary>
    /// The command line of a scaffolder: positional arguments in order, then the options of non-empty values, then the
    /// fixed arguments. Throws when <see cref="Validate"/> wouldn't pass.
    /// </summary>
    public static ScaffoldPlan Plan(Scaffolder scaffolder, IReadOnlyDictionary<string, string?> values)
    {
        if (Validate(scaffolder, values) is { } problem)
        {
            throw new ArgumentException(problem);
        }

        string ValueOf(string id) => scaffolder.Parameters.FirstOrDefault(p => p.Id == id) is { } parameter ? Value(values, parameter) : Value(values, id);
        var name = ValueOf("name") is { Length: > 0 } given ? given : null;
        if (name is null && scaffolder.Command == "controller" && Value(values, "model") is { Length: > 0 } model)
        {
            // The controller generator needs a name: the classic IDE's default, the model in the plural.
            name = Plural(model.Split('.')[^1]) + "Controller";
            values = new Dictionary<string, string?>(values) { ["name"] = name };
        }
        var folder = ValueOf("folder") is { Length: > 0 } dir ? dir.Replace('\\', '/').Trim('/') : null;
        var arguments = new List<string>();
        if (scaffolder.Engine == ScaffoldEngine.CodeGenerator)
        {
            foreach (var parameter in scaffolder.Parameters.Where(p => p.Positional && !SkippedPositional(scaffolder, p, values)))
            {
                arguments.Add(Value(values, parameter));
            }
        }

        foreach (var parameter in scaffolder.Parameters.Where(p => p.Option is not null && !p.Positional))
        {
            var value = Value(values, parameter);
            if (parameter.Kind == ScaffoldParameterKind.Bool)
            {
                if (bool.TryParse(value, out var on) && on)
                {
                    arguments.Add(parameter.Option!);
                }
            }
            else if (value.Length > 0 && !(scaffolder.Engine == ScaffoldEngine.DotnetNew && parameter.Kind == ScaffoldParameterKind.Folder))
            {
                arguments.Add(parameter.Option!);
                arguments.Add(parameter.Kind == ScaffoldParameterKind.Folder ? value.Replace('\\', '/').Trim('/') : value);
            }
        }

        arguments.AddRange(scaffolder.Fixed ?? []);
        return new ScaffoldPlan(scaffolder, scaffolder.Command, arguments, name, folder);
    }

    /// <summary>A simple English plural (Product → Products, Category → Categories, Box → Boxes).</summary>
    public static string Plural(string word) =>
        word.EndsWith('y') && word.Length > 1 && !"aeiou".Contains(char.ToLowerInvariant(word[^2]), StringComparison.Ordinal) ? word[..^1] + "ies"
        : word.EndsWith('s') || word.EndsWith('x') || word.EndsWith("ch", StringComparison.Ordinal) || word.EndsWith("sh", StringComparison.Ordinal) ? word + "es"
        : word + "s";

    /// <summary>A Razor Pages "CRUD" run takes neither a page name nor a template.</summary>
    private static bool SkippedPositional(Scaffolder scaffolder, ScaffoldParameter parameter, IReadOnlyDictionary<string, string?> values) =>
        scaffolder.Id == "pages.ef" && parameter.Positional && scaffolder.Parameters.FirstOrDefault(p => p.Id == "template") is { } template && Value(values, template) == "CRUD";

    private static string Value(IReadOnlyDictionary<string, string?> values, ScaffoldParameter parameter) =>
        values.TryGetValue(parameter.Id, out var value) && value is not null ? value.Trim() : parameter.Default ?? string.Empty;

    private static string Value(IReadOnlyDictionary<string, string?> values, string id) =>
        values.TryGetValue(id, out var value) && value is not null ? value.Trim() : string.Empty;

    /// <summary>A C# type name, possibly qualified (<c>Shop.Models.Product</c>).</summary>
    public static bool IsTypeName(string value) =>
        value.Split('.').All(part => part.Length > 0 && (char.IsLetter(part[0]) || part[0] == '_') && part.All(c => char.IsLetterOrDigit(c) || c == '_'));

    /// <summary>The empty minimal API endpoint group (<see cref="ScaffoldEngine.BuiltIn"/>).</summary>
    public static string EndpointsClass(string @namespace, string name, string route, bool fileScoped)
    {
        var method = name.EndsWith("Endpoints", StringComparison.Ordinal) ? name[..^"Endpoints".Length] : name;
        var tag = method.Length > 0 ? method : name;
        var indent = fileScoped ? string.Empty : "    ";
        var body = string.Join('\n', new[]
        {
            $"public static class {name}",
            "{",
            $"    public static RouteGroupBuilder Map{tag}Endpoints(this IEndpointRouteBuilder routes)",
            "    {",
            $"        var group = routes.MapGroup(\"{route.Replace("\"", string.Empty, StringComparison.Ordinal)}\").WithTags(\"{tag}\");",
            string.Empty,
            "        group.MapGet(\"/\", () => Results.Ok());",
            "        group.MapGet(\"/{id:int}\", (int id) => Results.Ok());",
            "        group.MapPost(\"/\", () => Results.Created());",
            "        group.MapPut(\"/{id:int}\", (int id) => Results.NoContent());",
            "        group.MapDelete(\"/{id:int}\", (int id) => Results.NoContent());",
            string.Empty,
            "        return group;",
            "    }",
            "}",
        }.Select(l => l.Length == 0 ? l : indent + l));
        return fileScoped
            ? $"namespace {@namespace};\n\n{body}\n"
            : $"namespace {@namespace}\n{{\n{body}\n}}\n";
    }
}
