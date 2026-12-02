using Codalus.Projects.Protocol;
using Codalus.Rpc;
using Codalus.Shell.Infrastructure;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Projects;
using Codalus.Workbench.Wcf;
using Codalus.Workbench.Web;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Scaffolding and service references (M15c, ADR 0041): Add New Scaffolded Item, and a project's OpenAPI and gRPC
/// references. The work runs in the build host (the user's dotnet-aspnet-codegenerator, the SDK's item templates,
/// project edits); this is the UI.
/// </summary>
public sealed partial class ShellHost
{
    public ScaffoldingService Scaffolding { get; private set; } = null!;

    public ServiceReferenceService ServiceReferences { get; private set; } = null!;

    private void InitializeWebTools()
    {
        Scaffolding = new ScaffoldingService(Solutions, ProjectManagement, Workbench.Output);
        ServiceReferences = new ServiceReferenceService(Solutions);
        WcfReferences = new WcfReferenceService(Solutions, Workbench.Output);
    }

    /// <summary>Add New Scaffolded Item, for the selected project (or folder), or <paramref name="project"/>.</summary>
    public ScaffoldViewModel? OpenAddScaffoldedItem(string? project = null, string? folder = null)
    {
        if (!RequireTrustedSolution(Localizer.Get("msg.webTools.scaffoldingFeature", "Scaffolding")))
        {
            return null;
        }

        var target = project is not null ? (Path.GetFullPath(project), folder is null ? null : Path.GetFullPath(folder)) : ItemTarget() is { } selected ? (selected.Project, selected.Folder) : ((string, string?)?)null;
        if (target is not { } chosen)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.webTools.selectAProjectOrOneOf", "Select a project or one of its folders to scaffold into."), TimeSpan.FromSeconds(4));
            return null;
        }

        foreach (var open in Layout.Documents.OfType<SolutionManagementDocument>().Where(d => d.ViewModel is ScaffoldViewModel).ToList())
        {
            Layout.CloseDocument(open);
        }

        var viewModel = new ScaffoldViewModel(chosen.Item1, chosen.Item2, RunScaffolderAsync, InstallScaffoldingAsync);
        Layout.OpenDocument(new SolutionManagementDocument("scaffold", Localizer.Get("msg.webTools.addNewScaffoldedItem", "Add New Scaffolded Item"), viewModel), focus: true);
        _ = LoadScaffoldStateAsync(viewModel);
        return viewModel;
    }

    /// <summary>The code generator's state, and the models and contexts Roslyn knows, for the form.</summary>
    private async Task LoadScaffoldStateAsync(ScaffoldViewModel form)
    {
        // The code generator's state first: the form needs it; the suggestions only help.
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            form.Status = await Scaffolding.StatusAsync(form.Project, limit.Token).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException)
        {
            form.Error = ex is OperationCanceledException ? Localizer.Get("msg.webTools.codeGeneratorDidntAnswer", "dotnet-aspnet-codegenerator didn't answer within 2 minutes; see the Scaffolding output.") : ex.Message;
        }

        try
        {
            // Roslyn's contexts, while the C# workspace is loading too, but not for long.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var contexts = await EntityFramework.ContextsAsync(fromTool: false, limit.Token).WaitAsync(limit.Token).ConfigureAwait(true);
            var mine = contexts.Where(c => SolutionService.PathComparer.Equals(c.Project, form.Project)).ToList();
            var offered = mine.Count > 0 ? mine : [.. contexts];
            form.SetSuggestions([.. offered.SelectMany(c => c.Entities)], [.. offered.Select(c => c.Name)]);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException or OperationCanceledException)
        {
            // No language service yet: the fields take typed names.
        }
    }
    private async Task RunScaffolderAsync(ScaffoldViewModel form)
    {
        if (form.Scaffolder is not { } scaffolder)
        {
            return;
        }

        try
        {
            var result = await Scaffolding.RunAsync(form.Project, scaffolder, form.Values(), CancellationToken.None).ConfigureAwait(true);
            var created = result.Created.Count;
            var modified = string.Join(", ", result.Modified.Select(Path.GetFileName));
            form.Result = (created == 1, result.Modified.Count > 0) switch
            {
                (true, true) => Localizer.Format("msg.webTools.addedOneFileAndChanged", "Added 1 file and changed {0}.", modified),
                (true, false) => Localizer.Get("msg.webTools.addedOneFile", "Added 1 file."),
                (false, true) => Localizer.Format("msg.webTools.addedFilesAndChanged", "Added {0} files and changed {1}.", created, modified),
                _ => Localizer.Format("msg.webTools.addedFiles", "Added {0} files.", created),
            };
            var open = result.Created.Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f.EndsWith(".cshtml.cs", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .FirstOrDefault() ?? (result.Created.Count > 0 ? result.Created[0] : null);
            if (open is not null)
            {
                await OpenFileAsync(open, preview: false).ConfigureAwait(true);
            }
        }
        catch (ScaffoldToolMissingException ex)
        {
            form.Status = ex.Status;
            form.Error = Localizer.Format("msg.webTools.useInstallToAddIt", "{0} Use Install to add it.", ex.Message);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException or OperationCanceledException)
        {
            form.Error = ex.Message;
            Scaffolding.Channel.AppendLine("error: " + ex.Message);
        }
    }

    private async Task InstallScaffoldingAsync(ScaffoldViewModel form)
    {
        var status = form.Status;
        var question = status is { ToolAvailable: false, ManifestListsTool: true }
            ? Localizer.Get("msg.webTools.restoreTheNetTools", "Restore the .NET tools (dotnet tool restore)? They are downloaded from your NuGet sources.")
            : Localizer.Format("msg.webTools.installCodeGeneratorAsLocalTool", "Install dotnet-aspnet-codegenerator {0} as a local tool of this solution, and add the packages the code generator needs to {1}? They are downloaded from your NuGet sources.", status?.DotnetVersion ?? string.Empty, Path.GetFileNameWithoutExtension(form.Project));
        if (!await Dialogs.ConfirmAsync(Localizer.Get("msg.webTools.installTheCodeGenerator", "Install the code generator"), question, Localizer.Get("msg.webTools.install", "Install")).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            form.Status = await Scaffolding.InstallAsync(form.Project, CancellationToken.None).ConfigureAwait(true);
            form.Result = form.NeedsTool ? null : Localizer.Get("msg.webTools.theCodeGeneratorIsReady", "The code generator is ready.");
            if (form.NeedsTool)
            {
                form.Error = form.Status.Message ?? Localizer.Get("msg.webTools.theCodeGeneratorStillCantRun", "The code generator still can't run; see the Scaffolding output.");
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonRpcRemoteException or JsonRpcConnectionLostException)
        {
            form.Error = ex.Message;
        }
    }

    // ------------------------------------------------------------------ service references

    /// <summary>
    /// The service references of the selected project (or <paramref name="project"/>); <paramref name="kind"/> picks the
    /// add form's kind (<see cref="ServiceReferencesViewModel.WcfKind"/> for Add Service Reference, M42).
    /// </summary>
    public ServiceReferencesViewModel? OpenServiceReferences(string? project = null, string? kind = null)
    {
        if (!RequireTrustedSolution(Localizer.Get("serviceReferences.serviceReferences", "Service references")))
        {
            return null;
        }

        if ((project is not null ? Path.GetFullPath(project) : CurrentProject()) is not { } chosen)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.webTools.selectAProjectToManageIts", "Select a project to manage its service references."), TimeSpan.FromSeconds(4));
            return null;
        }

        var id = "serviceReferences:" + chosen;
        if (Layout.FindDocument<SolutionManagementDocument>(id) is { ViewModel: ServiceReferencesViewModel existing } document)
        {
            Layout.OpenDocument(document, focus: true);
            if (kind == ServiceReferencesViewModel.WcfKind)
            {
                existing.KindLabel = "WCF";
            }

            return existing;
        }

        var viewModel = new ServiceReferencesViewModel(chosen, ServiceReferenceActionAsync);
        if (kind == ServiceReferencesViewModel.WcfKind)
        {
            viewModel.KindLabel = "WCF";
        }

        Layout.OpenDocument(new SolutionManagementDocument(id, Localizer.Format("msg.webTools.serviceReferencesTitle", "Service References ({0})", Path.GetFileNameWithoutExtension(chosen)), viewModel), focus: true);
        _ = viewModel.RunAsync("reload");
        return viewModel;
    }

    private async Task ServiceReferenceActionAsync(ServiceReferencesViewModel form, string action)
    {
        try
        {
            var selected = form.Selected?.Info;
            var wcf = form.Selected?.Wcf;
            switch (action)
            {
                case "reload":
                    break;
                case "browse":
                    if (Window is not null && await Window.PickFileAsync(
                            form.IsWcf ? Localizer.Get("msg.webTools.chooseAWsdlFile", "Choose a WSDL file") : form.IsOpenApi ? Localizer.Get("msg.webTools.chooseAnOpenApiDocument", "Choose an OpenAPI document") : Localizer.Get("msg.webTools.chooseAProtoFile", "Choose a .proto file"),
                            form.IsWcf ? Localizer.Get("msg.webTools.wsdlDocuments", "WSDL documents") : form.IsOpenApi ? Localizer.Get("msg.webTools.openApiDocuments", "OpenAPI documents") : "Protocol Buffers",
                            form.IsWcf ? ["*.wsdl", "*.xml"] : form.IsOpenApi ? ["*.json", "*.yaml", "*.yml"] : ["*.proto"]).ConfigureAwait(true) is { } picked)
                    {
                        form.Source = picked;
                    }

                    return;
                case "wcfStatus":
                    form.WcfStatus = await WcfToolStatusAsync(form.Project).ConfigureAwait(true);
                    return;
                case "installWcf":
                    await InstallSvcutilAsync(form).ConfigureAwait(true);
                    return;
                case "discover":
                {
                    var found = await DiscoverWcfServicesAsync().ConfigureAwait(true);
                    form.SetDiscovered(found);
                    form.Result = found.Count == 0 ? Localizer.Get("msg.webTools.noRunningCoreWcfService", "No running CoreWCF service publishes metadata. Run the service (Ctrl+F5) with ServiceMetadataBehavior.HttpGetEnabled, or enter its address.") : null;
                    return;
                }

                case "test" when wcf is not null:
                    OpenWcfTestClient(wcf.Inputs.FirstOrDefault() is { } input && !ServiceReferenceService.IsUrl(input) ? Path.GetFullPath(Path.Combine(wcf.Folder, input)) : wcf.Inputs.FirstOrDefault());
                    return;
                case "add" when form.IsWcf:
                {
                    if (form.WcfStatus is null or { ToolAvailable: false })
                    {
                        form.WcfStatus = await WcfToolStatusAsync(form.Project).ConfigureAwait(true);
                        if (form.NeedsWcfTool)
                        {
                            form.Error = form.WcfToolMessage;
                            return;
                        }
                    }

                    var result = await WcfReferences.AddAsync(form.WcfRequest(), CancellationToken.None).ConfigureAwait(true);
                    form.Result = Localizer.Format("msg.webTools.addedInConnectedServices", "Added {0} in Connected Services ({1}).", result.Reference.Name, string.Join(", ", result.Created.Select(Path.GetFileName)));
                    form.Source = string.Empty;
                    if (result.Reference.Code is { } code)
                    {
                        await OpenFileAsync(code, preview: true).ConfigureAwait(true);
                    }

                    break;
                }

                case "add":
                {
                    var (file, edit) = await ServiceReferences.AddAsync(form.Request(), CancellationToken.None).ConfigureAwait(true);
                    form.Result = edit.AddedPackages.Length > 0
                        ? Localizer.Format("msg.webTools.addedReferenceAndPackages", "Added {0} and the packages {1}. The code is generated when the project builds.", Path.GetFileName(file), string.Join(", ", edit.AddedPackages))
                        : Localizer.Format("msg.webTools.addedReference", "Added {0}. The code is generated when the project builds.", Path.GetFileName(file));
                    form.Source = string.Empty;
                    break;
                }

                case "save" or "refresh" when wcf is not null:
                {
                    var result = await WcfReferences.UpdateAsync(form.WcfUpdate()!, CancellationToken.None).ConfigureAwait(true);
                    form.Result = Localizer.Format("msg.webTools.generatedAgainFrom", "Generated {0} again from {1}.", result.Reference.Name, string.Join(", ", result.Reference.Inputs));
                    break;
                }

                case "open" when wcf is not null:
                    if (wcf.Code is { } reference)
                    {
                        await OpenFileAsync(reference, preview: false).ConfigureAwait(true);
                    }

                    return;
                case "remove" when wcf is not null:
                {
                    if (!await Dialogs.ConfirmAsync(
                            Localizer.Get("msg.webTools.removeTheServiceReference", "Remove the service reference"),
                            Localizer.Format("msg.webTools.removeTheWcfReferenceFromThe", "Remove {0} from {1}? Its folder goes to the trash; the System.ServiceModel packages stay.", wcf.Name, Path.GetFileNameWithoutExtension(form.Project)),
                            Localizer.Get("msg.webTools.remove", "Remove")).ConfigureAwait(true))
                    {
                        return;
                    }

                    await WcfReferences.RemoveAsync(form.Project, wcf.Name, CancellationToken.None).ConfigureAwait(true);
                    form.Result = Localizer.Format("msg.webTools.removed", "Removed {0}.", wcf.Name);
                    break;
                }

                case "save" when selected is not null:
                    await ServiceReferences.UpdateAsync(
                        new ServiceReferenceParams(form.Project, selected.Kind, selected.Path, selected.SourceUrl,
                            Empty(form.EditNamespace), Empty(form.EditClassName), selected.CodeGenerator, Empty(form.EditOptions),
                            selected.Kind == ServiceReferenceKinds.Grpc ? form.EditServices : null, selected.Access),
                        CancellationToken.None).ConfigureAwait(true);
                    form.Result = Localizer.Format("msg.webTools.saved", "Saved {0}.", Path.GetFileName(selected.Path));
                    break;
                case "refresh" when selected is not null:
                    await ServiceReferences.RefreshAsync(form.Project, selected, CancellationToken.None).ConfigureAwait(true);
                    form.Result = Localizer.Format("msg.webTools.downloadedAgainFrom", "Downloaded {0} again from {1}.", Path.GetFileName(selected.Path), selected.SourceUrl);
                    break;
                case "open" when selected is not null:
                    await OpenFileAsync(selected.Path, preview: false).ConfigureAwait(true);
                    return;
                case "remove" when selected is not null:
                {
                    if (!await Dialogs.ConfirmAsync(
                            Localizer.Get("msg.webTools.removeTheServiceReference", "Remove the service reference"),
                            Localizer.Format("msg.webTools.removeTheReferenceToFromThe", "Remove the reference to {0} from {1}? The document and the packages stay; delete them yourself if nothing else uses them.", Path.GetFileName(selected.Path), Path.GetFileNameWithoutExtension(form.Project)),
                            Localizer.Get("msg.webTools.remove", "Remove")).ConfigureAwait(true))
                    {
                        return;
                    }

                    await ServiceReferences.RemoveAsync(form.Project, selected, deleteFile: false, CancellationToken.None).ConfigureAwait(true);
                    form.Result = Localizer.Format("msg.webTools.removed", "Removed {0}.", Path.GetFileName(selected.Path));
                    break;
                }

                default:
                    return;
            }

            var references = await ServiceReferences.ListAsync(form.Project, CancellationToken.None).ConfigureAwait(true);
            form.SetReferences(references, await WcfReferences.ListAsync(form.Project, CancellationToken.None).ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or JsonRpcRemoteException or JsonRpcConnectionLostException or IOException or HttpRequestException or TaskCanceledException)
        {
            form.Error = ex.Message;
        }
    }

    private static string? Empty(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
