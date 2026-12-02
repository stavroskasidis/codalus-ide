using Codalus.Workbench.Localization;

namespace Codalus.Shell.ViewModels;

/// <summary>How a property is edited on a page.</summary>
public enum PropertyEditor
{
    Text,
    Bool,
    Choice,

    /// <summary>A semicolon-separated list (NoWarn, DefineConstants…).</summary>
    List,

    /// <summary>A path relative to the project.</summary>
    File,
}

/// <summary>
/// A property on a page (ADR 0013): the MSBuild property, how to edit it, and whether it can differ per configuration.
/// <see cref="Options"/> are the choices of <see cref="PropertyEditor.Choice"/> (value, label).
/// </summary>
public sealed record PropertyDefinition(string Name, string Label, string Description, PropertyEditor Editor = PropertyEditor.Text, bool PerConfiguration = false)
{
    public IReadOnlyList<(string Value, string Label)> Options { get; init; } = [];
}

/// <summary>A section of a page: its title, shown, and its <see cref="Id"/>, which the Visual Basic and F# pages find it by.</summary>
public sealed record PropertySection(string Title, IReadOnlyList<PropertyDefinition> Properties)
{
    public string Id { get; init; } = string.Empty;
}

/// <summary>
/// A property page. <see cref="IsLaunchProfiles"/> pages show the launch profile editor instead of properties,
/// <see cref="IsBuildEvents"/> pages the pre-build and post-build events (ADR 0034).
/// </summary>
public sealed record PropertyPage(string Id, string Title, IReadOnlyList<PropertySection> Sections, bool IsLaunchProfiles = false, bool IsBuildEvents = false)
{
    public IEnumerable<PropertyDefinition> Properties => Sections.SelectMany(s => s.Properties);
}

/// <summary>
/// The C# project property pages, as data (ADR 0013). Visual Basic and F# pages reuse the same view with their own
/// schema. <c>TargetFrameworks</c> is a pseudo property: the editor writes <c>TargetFramework</c> or
/// <c>TargetFrameworks</c> depending on how many frameworks there are.
/// </summary>
public static class ProjectPropertyPages
{
    public const string TargetFrameworksPseudo = "TargetFrameworks*";

    private static (string, string) O(string value, string? label = null) => (value, label ?? value);

    private static (string, string)[] Bool => [O("true", Localizer.Get("msg.projectPropertyPages.optionYes", "Yes")), O("false", Localizer.Get("msg.projectPropertyPages.optionNo", "No"))];

    public static IReadOnlyList<PropertyPage> CSharp =>
    [
        new("application", Localizer.Get("msg.projectPropertyPages.pageApplication", "Application"),
        [
            new(Localizer.Get("msg.projectPropertyPages.sectionGeneral", "General"),
            [
                new(TargetFrameworksPseudo, Localizer.Get("msg.projectPropertyPages.targetFrameworks", "Target frameworks"), Localizer.Get("msg.projectPropertyPages.targetFrameworksDescription", "The frameworks the project builds for, e.g. net11.0, or several separated by semicolons (net10.0;net11.0).")),
                new("OutputType", Localizer.Get("msg.projectPropertyPages.outputType", "Output type"), Localizer.Get("msg.projectPropertyPages.outputTypeDescription", "What the project builds."), PropertyEditor.Choice) { Options = [O("Exe", Localizer.Get("msg.projectPropertyPages.optionConsoleApplication", "Console application")), O("WinExe", Localizer.Get("msg.projectPropertyPages.optionWindowsApplication", "Windows application")), O("Library", Localizer.Get("msg.projectPropertyPages.optionClassLibrary", "Class library"))] },
                new("AssemblyName", Localizer.Get("msg.projectPropertyPages.assemblyName", "Assembly name"), Localizer.Get("msg.projectPropertyPages.assemblyNameDescription", "The name of the output assembly.")),
                new("RootNamespace", Localizer.Get("msg.projectPropertyPages.rootNamespace", "Default namespace"), Localizer.Get("msg.projectPropertyPages.rootNamespaceDescription", "The namespace of new files.")),
                new("StartupObject", Localizer.Get("msg.projectPropertyPages.startupObject", "Startup object"), Localizer.Get("msg.projectPropertyPages.startupObjectDescription", "The class whose Main method starts the program, when there is more than one.")),
                new("ApplicationIcon", Localizer.Get("msg.projectPropertyPages.applicationIcon", "Icon"), Localizer.Get("msg.projectPropertyPages.applicationIconDescription", "The application's .ico file."), PropertyEditor.File),
            ]) { Id = "general" },
            new(Localizer.Get("msg.projectPropertyPages.sectionLanguage", "Language"),
            [
                new("Nullable", Localizer.Get("msg.projectPropertyPages.nullable", "Nullable"), Localizer.Get("msg.projectPropertyPages.nullableDescription", "Nullable reference types."), PropertyEditor.Choice) { Options = [O("enable", Localizer.Get("msg.projectPropertyPages.optionEnable", "Enable")), O("disable", Localizer.Get("msg.projectPropertyPages.optionDisable", "Disable")), O("warnings", Localizer.Get("msg.projectPropertyPages.optionWarningsOnly", "Warnings only")), O("annotations", Localizer.Get("msg.projectPropertyPages.optionAnnotationsOnly", "Annotations only"))] },
                new("ImplicitUsings", Localizer.Get("msg.projectPropertyPages.implicitUsings", "Implicit global usings"), Localizer.Get("msg.projectPropertyPages.implicitUsingsDescription", "Adds common global using directives for the project's SDK."), PropertyEditor.Choice) { Options = [O("enable", Localizer.Get("msg.projectPropertyPages.optionEnable", "Enable")), O("disable", Localizer.Get("msg.projectPropertyPages.optionDisable", "Disable"))] },
                new("LangVersion", Localizer.Get("msg.projectPropertyPages.langVersion", "Language version"), Localizer.Get("msg.projectPropertyPages.langVersionDescription", "The C# language version."), PropertyEditor.Choice) { Options = [O("default", Localizer.Get("msg.projectPropertyPages.optionDefaultForTheFramework", "Default for the framework")), O("latest", Localizer.Get("msg.projectPropertyPages.optionLatest", "Latest")), O("latestMajor", Localizer.Get("msg.projectPropertyPages.optionLatestMajor", "Latest major")), O("preview", Localizer.Get("msg.projectPropertyPages.optionPreview", "Preview")), O("15.0", "C# 15"), O("14.0", "C# 14"), O("13.0", "C# 13"), O("12.0", "C# 12"), O("11.0", "C# 11"), O("10.0", "C# 10"), O("9.0", "C# 9"), O("8.0", "C# 8"), O("7.3", "C# 7.3")] },
            ]) { Id = "language" },
        ]),
        new("build", Localizer.Get("msg.projectPropertyPages.pageBuild", "Build"),
        [
            new(Localizer.Get("msg.projectPropertyPages.sectionGeneral", "General"),
            [
                new("DefineConstants", Localizer.Get("msg.projectPropertyPages.defineConstants", "Conditional compilation symbols"), Localizer.Get("msg.projectPropertyPages.defineConstantsDescription", "Symbols for #if, separated by semicolons. Keep $(DefineConstants) to add to the SDK's (DEBUG, TRACE, the framework)."), PropertyEditor.List, PerConfiguration: true),
                new("PlatformTarget", Localizer.Get("msg.projectPropertyPages.platformTarget", "Platform target"), Localizer.Get("msg.projectPropertyPages.platformTargetDescription", "The processor architecture."), PropertyEditor.Choice, PerConfiguration: true) { Options = [O("AnyCPU", Localizer.Get("msg.projectPropertyPages.optionAnyCPU", "Any CPU")), O("x64"), O("x86"), O("ARM64")] },
                new("Optimize", Localizer.Get("msg.projectPropertyPages.optimize", "Optimize code"), Localizer.Get("msg.projectPropertyPages.optimizeDescription", "Enables compiler optimizations."), PropertyEditor.Bool, PerConfiguration: true) { Options = Bool },
                new("AllowUnsafeBlocks", Localizer.Get("msg.projectPropertyPages.allowUnsafeBlocks", "Allow unsafe code"), Localizer.Get("msg.projectPropertyPages.allowUnsafeBlocksDescription", "Allows the unsafe keyword."), PropertyEditor.Bool) { Options = Bool },
                new("Deterministic", Localizer.Get("msg.projectPropertyPages.deterministic", "Deterministic"), Localizer.Get("msg.projectPropertyPages.deterministicDescription", "Produces identical output for identical inputs."), PropertyEditor.Bool) { Options = Bool },
                new("OutputPath", Localizer.Get("msg.projectPropertyPages.outputPath", "Output path"), Localizer.Get("msg.projectPropertyPages.outputPathDescription", "Where the build writes its output (default bin/<configuration>/)."), PropertyEditor.File, PerConfiguration: true),
            ]) { Id = "general" },
            new(Localizer.Get("msg.projectPropertyPages.sectionErrorsAndWarnings", "Errors and warnings"),
            [
                new("WarningLevel", Localizer.Get("msg.projectPropertyPages.warningLevel", "Warning level"), Localizer.Get("msg.projectPropertyPages.warningLevelDescription", "How many warnings the compiler reports."), PropertyEditor.Choice) { Options = [O("0"), O("1"), O("2"), O("3"), O("4"), O("9999", Localizer.Get("msg.projectPropertyPages.optionAll9999", "All (9999)"))] },
                new("TreatWarningsAsErrors", Localizer.Get("msg.projectPropertyPages.treatWarningsAsErrors", "Treat warnings as errors"), Localizer.Get("msg.projectPropertyPages.treatWarningsAsErrorsDescription", "Every warning fails the build."), PropertyEditor.Bool, PerConfiguration: true) { Options = Bool },
                new("WarningsAsErrors", Localizer.Get("msg.projectPropertyPages.warningsAsErrors", "Specific warnings as errors"), Localizer.Get("msg.projectPropertyPages.warningsAsErrorsDescription", "Warning codes that fail the build, separated by semicolons."), PropertyEditor.List),
                new("NoWarn", Localizer.Get("msg.projectPropertyPages.noWarn", "Suppress warnings"), Localizer.Get("msg.projectPropertyPages.noWarnDescription", "Warning codes to suppress, separated by semicolons. Keep $(NoWarn) to add to the SDK's."), PropertyEditor.List),
            ]),
            new(Localizer.Get("msg.projectPropertyPages.sectionOutput", "Output"),
            [
                new("DebugType", Localizer.Get("msg.projectPropertyPages.debugType", "Debug symbols"), Localizer.Get("msg.projectPropertyPages.debugTypeDescription", "What kind of debugging information the build produces."), PropertyEditor.Choice, PerConfiguration: true) { Options = [O("portable", Localizer.Get("msg.projectPropertyPages.optionPortablePDB", "Portable PDB")), O("embedded", Localizer.Get("msg.projectPropertyPages.optionEmbeddedInTheAssembly", "Embedded in the assembly")), O("full", Localizer.Get("msg.projectPropertyPages.optionFull", "Full")), O("none", Localizer.Get("msg.projectPropertyPages.optionNone", "None"))] },
                new("GenerateDocumentationFile", Localizer.Get("msg.projectPropertyPages.generateDocumentationFile", "Documentation file"), Localizer.Get("msg.projectPropertyPages.generateDocumentationFileDescription", "Writes the XML documentation file."), PropertyEditor.Bool) { Options = Bool },
                new("ProduceReferenceAssembly", Localizer.Get("msg.projectPropertyPages.produceReferenceAssembly", "Reference assembly"), Localizer.Get("msg.projectPropertyPages.produceReferenceAssemblyDescription", "Produces a reference assembly (faster incremental builds)."), PropertyEditor.Bool) { Options = Bool },
            ]),
        ]),
        new("package", Localizer.Get("msg.projectPropertyPages.pagePackage", "Package"),
        [
            new(Localizer.Get("msg.projectPropertyPages.sectionGeneral", "General"),
            [
                new("IsPackable", Localizer.Get("msg.projectPropertyPages.isPackable", "Packable"), Localizer.Get("msg.projectPropertyPages.isPackableDescription", "Whether dotnet pack produces a package for the project."), PropertyEditor.Bool) { Options = Bool },
                new("GeneratePackageOnBuild", Localizer.Get("msg.projectPropertyPages.generatePackageOnBuild", "Generate package on build"), Localizer.Get("msg.projectPropertyPages.generatePackageOnBuildDescription", "Packs on every build."), PropertyEditor.Bool) { Options = Bool },
                new("PackageId", Localizer.Get("msg.projectPropertyPages.packageId", "Package ID"), Localizer.Get("msg.projectPropertyPages.packageIdDescription", "The package's id (default: the assembly name).")),
                new("Version", Localizer.Get("msg.projectPropertyPages.version", "Version"), Localizer.Get("msg.projectPropertyPages.versionDescription", "The package and assembly version, e.g. 1.2.3 or 1.2.3-preview.1.")),
                new("Authors", Localizer.Get("msg.projectPropertyPages.authors", "Authors"), Localizer.Get("msg.projectPropertyPages.authorsDescription", "Separated by commas.")),
                new("Company", Localizer.Get("msg.projectPropertyPages.company", "Company"), string.Empty),
                new("Product", Localizer.Get("msg.projectPropertyPages.product", "Product"), string.Empty),
                new("Description", Localizer.Get("msg.projectPropertyPages.description", "Description"), Localizer.Get("msg.projectPropertyPages.descriptionDescription", "Shown in package managers.")),
                new("Copyright", Localizer.Get("msg.projectPropertyPages.copyright", "Copyright"), string.Empty),
                new("PackageTags", Localizer.Get("msg.projectPropertyPages.packageTags", "Tags"), Localizer.Get("msg.projectPropertyPages.packageTagsDescription", "Separated by semicolons."), PropertyEditor.List),
            ]) { Id = "general" },
            new(Localizer.Get("msg.projectPropertyPages.sectionLinksAndFiles", "Links and files"),
            [
                new("PackageProjectUrl", Localizer.Get("msg.projectPropertyPages.packageProjectUrl", "Project URL"), string.Empty),
                new("RepositoryUrl", Localizer.Get("msg.projectPropertyPages.repositoryUrl", "Repository URL"), string.Empty),
                new("PackageIcon", Localizer.Get("msg.projectPropertyPages.packageIcon", "Icon"), Localizer.Get("msg.projectPropertyPages.packageIconDescription", "A .png in the package (pack it with the project)."), PropertyEditor.File),
                new("PackageReadmeFile", "README", Localizer.Get("msg.projectPropertyPages.packageReadmeFileDescription", "A Markdown file in the package."), PropertyEditor.File),
            ]),
            new(Localizer.Get("msg.projectPropertyPages.sectionLicense", "License"),
            [
                new("PackageLicenseExpression", Localizer.Get("msg.projectPropertyPages.packageLicenseExpression", "License expression"), Localizer.Get("msg.projectPropertyPages.packageLicenseExpressionDescription", "An SPDX expression, e.g. MIT or Apache-2.0.")),
                new("PackageLicenseFile", Localizer.Get("msg.projectPropertyPages.packageLicenseFile", "License file"), Localizer.Get("msg.projectPropertyPages.packageLicenseFileDescription", "A license file in the package (instead of an expression)."), PropertyEditor.File),
                new("PackageRequireLicenseAcceptance", Localizer.Get("msg.projectPropertyPages.packageRequireLicenseAcceptance", "Require license acceptance"), Localizer.Get("msg.projectPropertyPages.packageRequireLicenseAcceptanceDescription", "Asks consumers to accept the license when they install the package."), PropertyEditor.Bool) { Options = Bool },
            ]),
            new(Localizer.Get("msg.projectPropertyPages.sectionSymbols", "Symbols"),
            [
                new("IncludeSymbols", Localizer.Get("msg.projectPropertyPages.includeSymbols", "Symbol package"), Localizer.Get("msg.projectPropertyPages.includeSymbolsDescription", "Also produces a symbol package."), PropertyEditor.Bool) { Options = Bool },
                new("SymbolPackageFormat", Localizer.Get("msg.projectPropertyPages.symbolPackageFormat", "Symbol package format"), string.Empty, PropertyEditor.Choice) { Options = [O("snupkg"), O("symbols.nupkg")] },
            ]),
        ]),
        new("codeAnalysis", Localizer.Get("msg.projectPropertyPages.pageCodeAnalysis", "Code Analysis"),
        [
            new(Localizer.Get("msg.projectPropertyPages.sectionAnalyzers", "Analyzers"),
            [
                new("EnableNETAnalyzers", Localizer.Get("msg.projectPropertyPages.enableNetAnalyzers", ".NET analyzers"), Localizer.Get("msg.projectPropertyPages.enableNetAnalyzersDescription", "Runs the .NET SDK's code analyzers."), PropertyEditor.Bool) { Options = Bool },
                new("AnalysisLevel", Localizer.Get("msg.projectPropertyPages.analysisLevel", "Analysis level"), Localizer.Get("msg.projectPropertyPages.analysisLevelDescription", "Which set of rules is enabled, by .NET version."), PropertyEditor.Choice) { Options = [O("latest", Localizer.Get("msg.projectPropertyPages.optionLatest", "Latest")), O("latest-recommended", Localizer.Get("msg.projectPropertyPages.optionLatestRecommended", "Latest, recommended")), O("latest-all", Localizer.Get("msg.projectPropertyPages.optionLatestAll", "Latest, all")), O("preview", Localizer.Get("msg.projectPropertyPages.optionPreview", "Preview")), O("none", Localizer.Get("msg.projectPropertyPages.optionNone", "None")), O("10.0"), O("9.0"), O("8.0")] },
                new("AnalysisMode", Localizer.Get("msg.projectPropertyPages.analysisMode", "Analysis mode"), Localizer.Get("msg.projectPropertyPages.analysisModeDescription", "How many rules are enabled as build warnings."), PropertyEditor.Choice) { Options = [O("Default", Localizer.Get("msg.projectPropertyPages.optionDefault", "Default")), O("Minimum", Localizer.Get("msg.projectPropertyPages.optionMinimum", "Minimum")), O("Recommended", Localizer.Get("msg.projectPropertyPages.optionRecommended", "Recommended")), O("All", Localizer.Get("msg.projectPropertyPages.optionAll", "All")), O("None", Localizer.Get("msg.projectPropertyPages.optionNone", "None"))] },
                new("EnforceCodeStyleInBuild", Localizer.Get("msg.projectPropertyPages.enforceCodeStyleInBuild", "Enforce code style on build"), Localizer.Get("msg.projectPropertyPages.enforceCodeStyleInBuildDescription", "Reports IDExxxx code style rules from .editorconfig in builds."), PropertyEditor.Bool) { Options = Bool },
                new("RunAnalyzersDuringBuild", Localizer.Get("msg.projectPropertyPages.runAnalyzersDuringBuild", "Run on build"), Localizer.Get("msg.projectPropertyPages.runAnalyzersDuringBuildDescription", "Runs analyzers when building."), PropertyEditor.Bool) { Options = Bool },
                new("RunAnalyzersDuringLiveAnalysis", Localizer.Get("msg.projectPropertyPages.runAnalyzersDuringLiveAnalysis", "Run live"), Localizer.Get("msg.projectPropertyPages.runAnalyzersDuringLiveAnalysisDescription", "Runs analyzers while editing."), PropertyEditor.Bool) { Options = Bool },
            ]),
        ]),
        new("signing", Localizer.Get("msg.projectPropertyPages.pageSigning", "Signing"),
        [
            new(Localizer.Get("msg.projectPropertyPages.sectionStrongNaming", "Strong naming"),
            [
                new("SignAssembly", Localizer.Get("msg.projectPropertyPages.signAssembly", "Sign the assembly"), Localizer.Get("msg.projectPropertyPages.signAssemblyDescription", "Gives the assembly a strong name."), PropertyEditor.Bool) { Options = Bool },
                new("AssemblyOriginatorKeyFile", Localizer.Get("msg.projectPropertyPages.assemblyOriginatorKeyFile", "Strong name key file"), Localizer.Get("msg.projectPropertyPages.assemblyOriginatorKeyFileDescription", "The .snk file."), PropertyEditor.File),
                new("DelaySign", Localizer.Get("msg.projectPropertyPages.delaySign", "Delay sign only"), Localizer.Get("msg.projectPropertyPages.delaySignDescription", "Reserves space for the signature, to be signed later."), PropertyEditor.Bool) { Options = Bool },
                new("PublicSign", Localizer.Get("msg.projectPropertyPages.publicSign", "Public sign"), Localizer.Get("msg.projectPropertyPages.publicSignDescription", "Signs with the public key only (open-source projects)."), PropertyEditor.Bool) { Options = Bool },
            ]),
        ]),
        new("buildEvents", Localizer.Get("msg.projectPropertyPages.pageBuildEvents", "Build Events"), [], IsBuildEvents: true),
        new("debug", Localizer.Get("msg.projectPropertyPages.pageDebug", "Debug"), [], IsLaunchProfiles: true),
    ];

    private static (string, string)[] OnOff => [O("On", Localizer.Get("msg.projectPropertyPages.optionOn", "On")), O("Off", Localizer.Get("msg.projectPropertyPages.optionOff", "Off"))];

    /// <summary>
    /// The Visual Basic pages (M35, ADR 0066): C#'s, with VB's options in place of C#'s language settings, and without
    /// what VB doesn't have (unsafe code, warning levels). Project-level imports are <c>Import</c> items, edited in
    /// the project file.
    /// </summary>
    public static IReadOnlyList<PropertyPage> VisualBasic =>
    [
        .. CSharp.Select(page => page with
        {
            Sections = [.. page.Sections.Select(section => section.Id == "language" && page.Id == "application"
                ? new PropertySection(Localizer.Get("msg.projectPropertyPages.sectionOptions", "Options"),
                [
                    new("OptionExplicit", "Option Explicit", Localizer.Get("msg.projectPropertyPages.vbOptionExplicitDescription", "Variables must be declared before they're used."), PropertyEditor.Choice) { Options = OnOff },
                    new("OptionStrict", "Option Strict", Localizer.Get("msg.projectPropertyPages.vbOptionStrictDescription", "No implicit narrowing conversions and no late binding."), PropertyEditor.Choice) { Options = OnOff },
                    new("OptionInfer", "Option Infer", Localizer.Get("msg.projectPropertyPages.vbOptionInferDescription", "Local variables' types are inferred from their initializers."), PropertyEditor.Choice) { Options = OnOff },
                    new("OptionCompare", "Option Compare", Localizer.Get("msg.projectPropertyPages.vbOptionCompareDescription", "How strings compare: by their binary value or as text, ignoring case."), PropertyEditor.Choice) { Options = [O("Binary"), O("Text")] },
                    new("LangVersion", Localizer.Get("msg.projectPropertyPages.langVersion", "Language version"), Localizer.Get("msg.projectPropertyPages.vbLangVersionDescription", "The Visual Basic language version."), PropertyEditor.Choice) { Options = [O("default", Localizer.Get("msg.projectPropertyPages.optionDefault", "Default")), O("latest", Localizer.Get("msg.projectPropertyPages.optionLatest", "Latest")), O("16.9", "Visual Basic 16.9"), O("16", "Visual Basic 16"), O("15.5", "Visual Basic 15.5"), O("15.3", "Visual Basic 15.3"), O("15", "Visual Basic 15"), O("14", "Visual Basic 14")] },
                ]) { Id = "language" }
                : section with
                {
                    Properties = [.. section.Properties
                        .Where(p => p.Name is not ("AllowUnsafeBlocks" or "WarningLevel"))
                        .Select(p => p.Name == "DefineConstants"
                            ? p with { Description = Localizer.Get("msg.projectPropertyPages.vbDefineConstantsDescription", "Constants for #If, separated by commas (DEBUG=-1,TRACE=-1). Keep $(DefineConstants) to add to the SDK's.") }
                            : p),
                        .. section.Id == "general" && page.Id == "build"
                            ? [new PropertyDefinition("RemoveIntegerChecks", Localizer.Get("msg.projectPropertyPages.removeIntegerChecks", "Remove integer overflow checks"), Localizer.Get("msg.projectPropertyPages.vbRemoveIntegerChecksDescription", "Integer arithmetic doesn't check for overflow."), PropertyEditor.Bool, PerConfiguration: true) { Options = Bool }]
                            : Array.Empty<PropertyDefinition>()],
                })],
        }),
    ];

    /// <summary>
    /// The F# pages (M36, ADR 0067): C#'s, with F#'s language settings (nullness checking, the F# version, warnings to
    /// turn on, other compiler flags) and tail calls, without unsafe code or warning levels.
    /// </summary>
    public static IReadOnlyList<PropertyPage> FSharp =>
    [
        .. CSharp.Select(page => page with
        {
            Sections = [.. page.Sections.Select(section => section.Id == "language" && page.Id == "application"
                ? new PropertySection(Localizer.Get("msg.projectPropertyPages.sectionLanguage", "Language"),
                [
                    new("Nullable", Localizer.Get("msg.projectPropertyPages.nullable", "Nullable"), Localizer.Get("msg.projectPropertyPages.fsNullableDescription", "Nullness checking (F# 9): reports nulls where the types don't allow them."), PropertyEditor.Choice) { Options = [O("enable", Localizer.Get("msg.projectPropertyPages.optionEnable", "Enable")), O("disable", Localizer.Get("msg.projectPropertyPages.optionDisable", "Disable"))] },
                    new("LangVersion", Localizer.Get("msg.projectPropertyPages.langVersion", "Language version"), Localizer.Get("msg.projectPropertyPages.fsLangVersionDescription", "The F# language version."), PropertyEditor.Choice) { Options = [O("default", Localizer.Get("msg.projectPropertyPages.optionDefault", "Default")), O("latest", Localizer.Get("msg.projectPropertyPages.optionLatest", "Latest")), O("preview", Localizer.Get("msg.projectPropertyPages.optionPreview", "Preview")), O("10.0", "F# 10"), O("9.0", "F# 9"), O("8.0", "F# 8"), O("7.0", "F# 7"), O("6.0", "F# 6")] },
                    new("WarnOn", Localizer.Get("msg.projectPropertyPages.warnOn", "Turn on warnings"), Localizer.Get("msg.projectPropertyPages.fsWarnOnDescription", "Warnings that are off by default to report, separated by semicolons (3390: XML documentation)."), PropertyEditor.List),
                    new("OtherFlags", Localizer.Get("msg.projectPropertyPages.otherFlags", "Other flags"), Localizer.Get("msg.projectPropertyPages.fsOtherFlagsDescription", "More options for the F# compiler (fsc), e.g. --warnon:1182.")),
                ]) { Id = "language" }
                : section with
                {
                    Properties = [.. section.Properties
                        .Where(p => p.Name is not ("AllowUnsafeBlocks" or "WarningLevel")),
                        .. section.Id == "general" && page.Id == "build"
                            ? [new PropertyDefinition("Tailcalls", Localizer.Get("msg.projectPropertyPages.tailcalls", "Tail calls"), Localizer.Get("msg.projectPropertyPages.fsTailcallsDescription", "Emits tail calls, so deep recursion doesn't overflow the stack (on in Release by default)."), PropertyEditor.Bool, PerConfiguration: true) { Options = Bool }]
                            : Array.Empty<PropertyDefinition>()],
                })],
        }),
    ];

    /// <summary>The pages for a project file: Visual Basic's for a <c>.vbproj</c>, F#'s for an <c>.fsproj</c>, C#'s otherwise.</summary>
    public static IReadOnlyList<PropertyPage> For(string project) =>
        project.EndsWith(".vbproj", StringComparison.OrdinalIgnoreCase) ? VisualBasic
        : project.EndsWith(".fsproj", StringComparison.OrdinalIgnoreCase) ? FSharp
        : CSharp;
}
