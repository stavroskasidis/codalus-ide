using System.Text.Json;
using System.Text.Json.Serialization;

namespace Codalus.Plugins.Protocol;

#pragma warning disable CA1819 // Properties should not return arrays: manifest DTOs.

/// <summary>The contents of <c>codalus-plugin.json</c> (ADR 0003).</summary>
public sealed record PluginManifest
{
    public const string FileName = "codalus-plugin.json";

    public required string Id { get; init; }

    public required string Version { get; init; }

    public string? DisplayName { get; init; }

    public string? Publisher { get; init; }

    public string? Description { get; init; }

    public required ManifestEngines Engines { get; init; }

    /// <summary>The plugin's code. Optional since API 0.2.4: a declarative plugin (languages, grammars, language servers) has none.</summary>
    public ManifestEntry? Entry { get; init; }

    /// <summary><c>shared</c> (default) or <c>dedicated</c>.</summary>
    public string? Isolation { get; init; }

    /// <summary>
    /// Where the plugin runs in a remote window (API 0.3.0, M21b, ADR 0057): <c>ui</c> (default) with the window, or
    /// <c>workspace</c> on the machine the workspace is on, next to its files and tools.
    /// </summary>
    public string? RunsOn { get; init; }

    public string[]? ActivationEvents { get; init; }

    /// <summary>
    /// What the plugin does beyond its contributions (M22c, ADR 0060): <c>network</c>, <c>processes</c>,
    /// <c>fileSystem</c> (outside the workspace) and <c>secrets</c>. Shown before install; informative, not enforced.
    /// </summary>
    public string[]? Permissions { get; init; }

    public ManifestContributions? Contributes { get; init; }

    public bool EnableProposedApi { get; init; }
}

public sealed record ManifestEngines(string Codalus);

/// <summary><see cref="Runtime"/> must be <c>dotnet</c> in v0.</summary>
public sealed record ManifestEntry(string Runtime, string Assembly)
{
    /// <summary>Optional full name of the <c>ICodalusPlugin</c> type; otherwise the single implementing type is used.</summary>
    public string? Type { get; init; }
}

public sealed record ManifestContributions
{
    public ManifestCommand[]? Commands { get; init; }

    /// <summary>Location → items; locations are <c>commandPalette</c>, <c>menuBar/&lt;menu&gt;</c> and <c>toolWindow/title</c>.</summary>
    public Dictionary<string, ManifestMenuItem[]>? Menus { get; init; }

    public JsonElement[]? Keybindings { get; init; }

    public ManifestToolWindow[]? ToolWindows { get; init; }

    /// <summary>The plugin's own toolbars (API 1.5.0): shown after the standard toolbar's buttons while one of their items is.</summary>
    public ManifestToolbar[]? Toolbars { get; init; }

    /// <summary>
    /// Controls on toolbars and the status bar (API 1.5.0): buttons, menu buttons, drop-downs, search boxes, check boxes and
    /// labels on <c>toolbar/standard</c>, the plugin's <c>toolbar/&lt;id&gt;</c>, <c>statusBar/left</c> or <c>statusBar/right</c>.
    /// </summary>
    public ManifestToolbarItem[]? ToolbarItems { get; init; }

    public ManifestSettings? Settings { get; init; }

    /// <summary>Languages: ids, file patterns and a <c>language-configuration.json</c> (API 0.2.4, ADR 0016).</summary>
    public ManifestLanguage[]? Languages { get; init; }

    /// <summary>TextMate grammars (JSON or plist files in the plugin's folder).</summary>
    public ManifestGrammar[]? Grammars { get; init; }

    /// <summary>LSP servers the shell starts and supervises for the plugin's languages (no plugin code is loaded).</summary>
    public ManifestLanguageServer[]? LanguageServers { get; init; }

    /// <summary>Snippet files in VS Code's format, for a language (API 0.2.5, M12b).</summary>
    public ManifestSnippets[]? Snippets { get; init; }

    /// <summary>Color themes in VS Code's format (API 1.0, M22a): no plugin code, so a declarative plugin can be one.</summary>
    public ManifestTheme[]? Themes { get; init; }

    /// <summary>File icon themes in VS Code's format (API 1.0, M22a; raster icons).</summary>
    public ManifestIconTheme[]? IconThemes { get; init; }

    /// <summary>Debug adapters (DAP) for launch configurations of their <c>type</c> (API 1.0, M22a); no plugin code needed.</summary>
    public ManifestDebugger[]? Debuggers { get; init; }

    /// <summary>Custom editors for files by name pattern (API 1.0, M22a); activation event <c>onCustomEditor:&lt;viewType&gt;</c>.</summary>
    public ManifestCustomEditor[]? CustomEditors { get; init; }

    /// <summary>Authentication providers (API 1.0, M22a): the plugin activates when a session is asked of one (<c>onAuthenticationRequest:&lt;id&gt;</c>).</summary>
    public ManifestAuthentication[]? Authentication { get; init; }

    /// <summary>Rows for the Properties window, from a command (API 0.2.8, M26, ADR 0033).</summary>
    public ManifestPropertyProvider[]? PropertyProviders { get; init; }

    /// <summary>Macros for External Tools' arguments, from a command (API 0.2.8, M26, ADR 0033).</summary>
    public ManifestToolMacro[]? ExternalToolMacros { get; init; }

    /// <summary>Custom tools (single-file generators) a project item's <c>Generator</c> names (API 0.2.8, M26b, ADR 0035).</summary>
    public ManifestCustomTool[]? CustomTools { get; init; }

    /// <summary>Git hosting providers (API 0.2.6, ADR 0031): known to the shell before the plugin runs.</summary>
    public ManifestHostingProvider[]? HostingProviders { get; init; }

    /// <summary>Language model providers (proposed, M28a, ADR 0062): activated only when the user picks one.</summary>
    public ManifestLanguageModelProvider[]? LanguageModelProviders { get; init; }

    /// <summary>
    /// Tools for AI agents (proposed, ADR 0092): offered to AI Chat's agents and <c>codalus mcp</c> beside the IDE's own,
    /// each call after the user allows it; the plugin activates at the first call (<c>onAiTool:&lt;name&gt;</c>).
    /// </summary>
    public ManifestAiTool[]? AiTools { get; init; }
}

/// <summary>
/// A tool for AI agents: its <see cref="Name"/> (snake_case, activation event <c>onAiTool:&lt;name&gt;</c>), what it does for
/// the model, and its input as a JSON schema (an object; an empty object schema when left out).
/// </summary>
public sealed record ManifestAiTool(string Name, string Description)
{
    public System.Text.Json.JsonElement? InputSchema { get; init; }
}

/// <summary>
/// A language model provider: <see cref="Id"/> (activation event <c>onLanguageModelProvider:&lt;id&gt;</c>), the name users
/// see, and whether its models run on this machine (<see cref="Local"/>: nothing leaves it).
/// </summary>
public sealed record ManifestLanguageModelProvider(string Id, string Label)
{
    public string? Description { get; init; }

    public bool Local { get; init; }
}

/// <summary>
/// A Git hosting provider: <see cref="Id"/> (activation event <c>onHostingProvider:&lt;id&gt;</c>), the name users see, and
/// the hosts its remotes are on by default (enterprise hosts are known once the user signs in to them).
/// </summary>
public sealed record ManifestHostingProvider(string Id, string Label)
{
    public string[]? Hosts { get; init; }

    /// <summary>A setting holding the server's URL (an enterprise server): its host counts as one of <see cref="Hosts"/>.</summary>
    public string? ServerSetting { get; init; }

    /// <summary>A built-in icon name.</summary>
    public string? Icon { get; init; }

    /// <summary>
    /// The provider signs in as the operating system's user (<c>HostingProvider.SignInIntegratedAsync</c>) on a self-hosted
    /// server: the server in <see cref="ServerSetting"/>, when its host isn't one of <see cref="Hosts"/>. Since API 1.2.0.
    /// </summary>
    public bool IntegratedSignIn { get; init; }
}

/// <summary>
/// A Properties window provider: <see cref="Command"/> gets <c>{ kind, path?, project? }</c> of the Solution Explorer's
/// selection and returns <c>[{ category?, name, value, description? }]</c> (read-only rows). <see cref="When"/> limits it.
/// </summary>
public sealed record ManifestPropertyProvider(string Command)
{
    public string? When { get; init; }
}

/// <summary>An External Tools macro <c>$(Name)</c>: <see cref="Command"/> returns its value as a string.</summary>
public sealed record ManifestToolMacro(string Name, string Command)
{
    public string? Description { get; init; }
}

/// <summary>
/// A custom tool <see cref="Name"/> (the value of an item's <c>Generator</c> metadata): <see cref="Command"/> gets
/// <c>{ path, content, namespace, project }</c> and returns the generated text, or <c>{ content, extension }</c>. The
/// output is written next to the input with <see cref="Extension"/> (default <c>.cs</c>).
/// </summary>
public sealed record ManifestCustomTool(string Name, string Command)
{
    public string? Extension { get; init; }

    public string? Description { get; init; }
}

/// <summary>A snippet file, as in VS Code's <c>contributes.snippets</c>: <c>{ language, path }</c>, the path relative to the plugin's folder.</summary>
public sealed record ManifestSnippets(string Language, string Path);

/// <summary>
/// A color theme: <see cref="Id"/> is the <c>workbench.colorTheme</c> value, <see cref="UiTheme"/> its base
/// (<c>vs</c>, <c>vs-dark</c>, <c>hc-black</c> or <c>hc-light</c>), <see cref="Path"/> its file (VS Code's
/// <c>colors</c>, <c>tokenColors</c> and <c>semanticTokenColors</c>) in the plugin's folder.
/// </summary>
public sealed record ManifestTheme(string Id, string Label, string UiTheme, string Path);

/// <summary>A file icon theme: <see cref="Id"/> is the <c>workbench.iconTheme</c> value, <see cref="Path"/> its file.</summary>
public sealed record ManifestIconTheme(string Id, string Label, string Path);

/// <summary>
/// A custom editor: files whose names match one of <see cref="FilenamePatterns"/> (<c>*.todo.json</c>) open in it, unless
/// the user chooses the text editor (Open With).
/// </summary>
public sealed record ManifestCustomEditor(string ViewType, string DisplayName, string[] FilenamePatterns);

/// <summary>An authentication provider the plugin offers: its id and the name users see.</summary>
public sealed record ManifestAuthentication(string Id, string Label);

/// <summary>
/// A debug adapter speaking DAP over stdio: launch configurations whose <c>type</c> is <see cref="Type"/> start
/// <see cref="Command"/> (a path in the plugin's folder, or a program on the PATH) with <see cref="Args"/>
/// (<c>${pluginDir}</c> is the plugin's folder), and send the configuration as the <c>launch</c> request.
/// </summary>
public sealed record ManifestDebugger(string Type, string Label, string Command)
{
    public string[]? Args { get; init; }

    /// <summary>Languages whose files the debugger is for (shown when there's no configuration yet).</summary>
    public string[]? Languages { get; init; }
}

/// <summary>A language, as in VS Code's <c>contributes.languages</c>. Paths are relative to the plugin's folder.</summary>
public sealed record ManifestLanguage(string Id)
{
    public string[]? Aliases { get; init; }

    public string[]? Extensions { get; init; }

    public string[]? Filenames { get; init; }

    public string[]? FilenamePatterns { get; init; }

    public string? FirstLine { get; init; }

    public string? Configuration { get; init; }
}

/// <summary>A TextMate grammar, as in VS Code's <c>contributes.grammars</c>.</summary>
public sealed record ManifestGrammar(string ScopeName, string Path)
{
    public string? Language { get; init; }

    public Dictionary<string, string>? EmbeddedLanguages { get; init; }
}

/// <summary>
/// An LSP server over stdio: <see cref="Command"/> is a file in the plugin's folder (a <c>.dll</c> runs with
/// <c>dotnet</c>) or a program on <c>PATH</c>; <c>${pluginDir}</c> in it and in <see cref="Args"/> is the plugin's folder.
/// </summary>
public sealed record ManifestLanguageServer(string Id, string[] Languages, string Command)
{
    public string? Name { get; init; }

    public string[]? Args { get; init; }

    /// <summary>Only <c>stdio</c> in this version.</summary>
    public string? Transport { get; init; }

    public JsonElement? InitializationOptions { get; init; }

    /// <summary>The settings section answered for <c>workspace/configuration</c> (e.g. <c>ini</c> for <c>ini.*</c> settings).</summary>
    public string? SettingsSection { get; init; }
}

public sealed record ManifestCommand(string Id, string Title)
{
    public string? Category { get; init; }

    public string? Enablement { get; init; }
}

public sealed record ManifestMenuItem(string Command)
{
    public string? Group { get; init; }

    public int Order { get; init; }

    public string? When { get; init; }
}

/// <summary><see cref="Location"/>: left, right or bottom. <see cref="Kind"/>: tree or markdown.</summary>
public sealed record ManifestToolWindow(string Id, string Title)
{
    public string? Location { get; init; }

    public string? Kind { get; init; }

    public string? Icon { get; init; }
}

/// <summary>A plugin's toolbar (API 1.5.0).</summary>
public sealed record ManifestToolbar(string Id, string Title);

/// <summary>A control on a toolbar or the status bar (API 1.5.0).</summary>
/// <param name="Id">Its id, unique in the plugin: <c>Window.SetToolbarItem</c> names it.</param>
/// <param name="Location"><c>toolbar/standard</c>, <c>toolbar/&lt;the plugin's toolbar&gt;</c>, <c>statusBar/left</c> or <c>statusBar/right</c>.</param>
/// <param name="Kind"><c>button</c>, <c>menuButton</c>, <c>dropdown</c>, <c>search</c>, <c>checkbox</c> or <c>label</c>.</param>
public sealed record ManifestToolbarItem(string Id, string Location, string Kind)
{
    /// <summary>The command the control runs: with the chosen option, the text, or true/false as its argument.</summary>
    public string? Command { get; init; }

    public string? Title { get; init; }

    /// <summary>A name of the IDE's icon set.</summary>
    public string? Icon { get; init; }

    public string? Tooltip { get; init; }

    /// <summary>A search box's hint.</summary>
    public string? Placeholder { get; init; }

    /// <summary>A drop-down's options.</summary>
    public string[]? Options { get; init; }

    /// <summary>A menu button's commands.</summary>
    public string[]? Items { get; init; }

    /// <summary>A drop-down's or search box's width, in pixels.</summary>
    public int? Width { get; init; }

    public string? When { get; init; }

    public int Order { get; init; }
}

public sealed record ManifestSettings
{
    public string? Title { get; init; }

    public Dictionary<string, ManifestSetting>? Properties { get; init; }
}

public sealed record ManifestSetting(string Type)
{
    /// <summary>The setting's name in the Settings UI (API 1.4.0); without one, it's made from the key's last part.</summary>
    public string? Title { get; init; }

    public JsonElement? Default { get; init; }

    public string? Description { get; init; }

    public string[]? Enum { get; init; }

    public string[]? EnumDescriptions { get; init; }

    public double? Minimum { get; init; }

    public double? Maximum { get; init; }

    /// <summary><c>user</c> or <c>workspace</c> (default).</summary>
    public string? Scope { get; init; }

    public int Order { get; init; }
}

#pragma warning restore CA1819

/// <summary>Source-generated serialization for the protocol and the manifest (AOT-safe for the shell).</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(PluginManifest))]
[JsonSerializable(typeof(HostInitializeParams))]
[JsonSerializable(typeof(HostInitializeResult))]
[JsonSerializable(typeof(LoadPluginsParams))]
[JsonSerializable(typeof(LoadPluginsResult))]
[JsonSerializable(typeof(ActivatePluginParams))]
[JsonSerializable(typeof(ActivatePluginResult))]
[JsonSerializable(typeof(PluginIdParams))]
[JsonSerializable(typeof(EmptyParams))]
[JsonSerializable(typeof(EmptyResult))]
[JsonSerializable(typeof(CommandRegistrationParams))]
[JsonSerializable(typeof(ExecuteCommandParams))]
[JsonSerializable(typeof(ExecuteCommandResult))]
[JsonSerializable(typeof(ShowNotificationParams))]
[JsonSerializable(typeof(ShowNotificationResult))]
[JsonSerializable(typeof(ShowQuickPickParams))]
[JsonSerializable(typeof(ShowQuickPickResult))]
[JsonSerializable(typeof(ShowInputBoxParams))]
[JsonSerializable(typeof(ProgressStartParams))]
[JsonSerializable(typeof(ProgressReportParams))]
[JsonSerializable(typeof(ProgressIdParams))]
[JsonSerializable(typeof(ViewSetParams))]
[JsonSerializable(typeof(ViewEventParams))]
[JsonSerializable(typeof(CustomEditorOpenParams))]
[JsonSerializable(typeof(ViewIdParams))]
[JsonSerializable(typeof(CustomEditorTextParams))]
[JsonSerializable(typeof(FsSchemeParams))]
[JsonSerializable(typeof(AuthProviderParams))]
[JsonSerializable(typeof(ScmProviderParams))]
[JsonSerializable(typeof(ScmUpdateParams))]
[JsonSerializable(typeof(ScmRequestParams))]
[JsonSerializable(typeof(ScmOriginalResult))]
[JsonSerializable(typeof(ScmAnswerResult))]
[JsonSerializable(typeof(ShowDialogParams))]
[JsonSerializable(typeof(ShowDialogResult))]
[JsonSerializable(typeof(DialogButtonParams))]
[JsonSerializable(typeof(DialogButtonResult))]
[JsonSerializable(typeof(ShowMessageParams))]
[JsonSerializable(typeof(ShowMessageResult))]
[JsonSerializable(typeof(DialogIdParams))]
[JsonSerializable(typeof(PickFolderParams))]
[JsonSerializable(typeof(PickFolderResult))]
[JsonSerializable(typeof(AuthGetSessionParams))]
[JsonSerializable(typeof(AuthRequestParams))]
[JsonSerializable(typeof(AuthSessionResult))]
[JsonSerializable(typeof(AuthSessionsResult))]
[JsonSerializable(typeof(FsChangedParams))]
[JsonSerializable(typeof(FsRequestParams))]
[JsonSerializable(typeof(FsStatResult))]
[JsonSerializable(typeof(FsReadDirectoryResult))]
[JsonSerializable(typeof(FsReadFileResult))]
[JsonSerializable(typeof(ShowInputBoxResult))]
[JsonSerializable(typeof(OutputParams))]
[JsonSerializable(typeof(StatusBarUpdateParams))]
[JsonSerializable(typeof(ToolbarItemSetParams))]
[JsonSerializable(typeof(StatusBarRemoveParams))]
[JsonSerializable(typeof(TreeViewRefreshParams))]
[JsonSerializable(typeof(GetTreeChildrenParams))]
[JsonSerializable(typeof(GetTreeChildrenResult))]
[JsonSerializable(typeof(MarkdownViewSetParams))]
[JsonSerializable(typeof(LogParams))]
[JsonSerializable(typeof(SettingsDidChangeParams))]
[JsonSerializable(typeof(WorkspaceSolutionDto))]
[JsonSerializable(typeof(GetSolutionResult))]
[JsonSerializable(typeof(ProjectOutputParams))]
[JsonSerializable(typeof(ProjectOutputDto))]
[JsonSerializable(typeof(DocumentUrisParams))]
[JsonSerializable(typeof(WorkspacePackagesParams))]
[JsonSerializable(typeof(WorkspacePackagesResult))]
[JsonSerializable(typeof(WorkspacePropertiesParams))]
[JsonSerializable(typeof(WorkspacePropertiesResult))]
[JsonSerializable(typeof(TestCandidatesResultDto))]
[JsonSerializable(typeof(TypeOutlineParamsDto))]
[JsonSerializable(typeof(TypeOutlineResult))]
[JsonSerializable(typeof(BuildStartParams))]
[JsonSerializable(typeof(BuildResultDto))]
[JsonSerializable(typeof(BuildFinishedParams))]
[JsonSerializable(typeof(DebugLaunchParams))]
[JsonSerializable(typeof(DebugAttachParams))]
[JsonSerializable(typeof(DebugSessionDto))]
[JsonSerializable(typeof(DebugSessionParams))]
[JsonSerializable(typeof(DebugEndedParams))]
[JsonSerializable(typeof(DebugVisualizerDto))]
[JsonSerializable(typeof(DebugVisualizerIdParams))]
[JsonSerializable(typeof(DebugVisualizeParams))]
[JsonSerializable(typeof(DebugVisualizerViewDto))]
[JsonSerializable(typeof(DebugEvaluateParams))]
[JsonSerializable(typeof(DebugValueDto))]
[JsonSerializable(typeof(TerminalCreateParams))]
[JsonSerializable(typeof(TerminalDto))]
[JsonSerializable(typeof(TerminalIdParams))]
[JsonSerializable(typeof(TerminalTextParams))]
[JsonSerializable(typeof(TerminalOutputParams))]
[JsonSerializable(typeof(TerminalExitedParams))]
[JsonSerializable(typeof(TestControllerParams))]
[JsonSerializable(typeof(TestControllerIdParams))]
[JsonSerializable(typeof(TestItemsUpdateParams))]
[JsonSerializable(typeof(TestProfilesParams))]
[JsonSerializable(typeof(TestRunParams))]
[JsonSerializable(typeof(TestRunStartedParams))]
[JsonSerializable(typeof(TestRunResultDto))]
[JsonSerializable(typeof(TestRunUpdateParams))]
[JsonSerializable(typeof(TestRunCoverageParams))]
[JsonSerializable(typeof(TestRunIdParams))]
[JsonSerializable(typeof(HostingProviderParams))]
[JsonSerializable(typeof(HostingDeviceCodeParams))]
[JsonSerializable(typeof(SecretParams))]
[JsonSerializable(typeof(SecretResult))]
[JsonSerializable(typeof(HostingResolveParams))]
[JsonSerializable(typeof(HostingResolveResult))]
[JsonSerializable(typeof(HostingIdParams))]
[JsonSerializable(typeof(HostingAccountResult))]
[JsonSerializable(typeof(HostingSignInParams))]
[JsonSerializable(typeof(HostingAccountDto))]
[JsonSerializable(typeof(HostingRepositoryParams))]
[JsonSerializable(typeof(HostingRepositoryInfoDto))]
[JsonSerializable(typeof(HostingPullRequestsParams))]
[JsonSerializable(typeof(PullRequestsResult))]
[JsonSerializable(typeof(HostingPullRequestParams))]
[JsonSerializable(typeof(PullRequestDetailsDto))]
[JsonSerializable(typeof(HostingCheckoutParams))]
[JsonSerializable(typeof(PullRequestCheckoutDto))]
[JsonSerializable(typeof(HostingCreatePullRequestParams))]
[JsonSerializable(typeof(PullRequestDto))]
[JsonSerializable(typeof(HostingBranchStatusParams))]
[JsonSerializable(typeof(BranchStatusDto))]
[JsonSerializable(typeof(HostingWorkItemsParams))]
[JsonSerializable(typeof(WorkItemsResult))]
[JsonSerializable(typeof(HostingOwnersResult))]
[JsonSerializable(typeof(HostingPublishParams))]
[JsonSerializable(typeof(PublishedRepositoryDto))]
[JsonSerializable(typeof(LanguageModelProviderParams))]
[JsonSerializable(typeof(AiToolParams))]
[JsonSerializable(typeof(AiToolInvokeParams))]
[JsonSerializable(typeof(AiToolResultDto))]
[JsonSerializable(typeof(LanguageModelProviderIdParams))]
[JsonSerializable(typeof(LanguageModelsResult))]
[JsonSerializable(typeof(LanguageModelStatusDto))]
[JsonSerializable(typeof(ChatParams))]
[JsonSerializable(typeof(ChatPartParams))]
[JsonSerializable(typeof(ChatResultDto))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public sealed partial class PluginJsonContext : JsonSerializerContext;
