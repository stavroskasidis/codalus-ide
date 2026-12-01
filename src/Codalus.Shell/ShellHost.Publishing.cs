using Codalus.Platform;
using Codalus.Projects.Protocol;
using Codalus.Shell.ViewModels;
using Codalus.Workbench.Publishing;
using Codalus.Workbench.Localization;

namespace Codalus.Shell;

/// <summary>
/// Publishing (M17c, ADR 0042): the Publish page of a project with its publish profiles, and publishing through the
/// build host's <c>Publish</c> or <c>PublishContainer</c> target, so trim and AOT warnings reach the Error List.
/// </summary>
public sealed partial class ShellHost
{
    /// <summary>Opens a project's Publish page (its profiles; a folder profile is made when it has none); a MAUI app's opens the Archive Manager.</summary>
    public PublishViewModel? OpenPublish(string? argument = null)
    {
        if (!RequireTrustedSolution("Publishing") || RequireProject(argument, "publish") is not { } project)
        {
            return null;
        }

        if (!Solutions.Projects.TryGetValue(project, out var info) || info.IsComposeProject || info.TargetFrameworks.Length == 0)
        {
            StatusBar.ShowMessage(Localizer.Get("msg.publishing.selectAnApplicationProjectToPublish", "Select an application project to publish."), TimeSpan.FromSeconds(4));
            return null;
        }

        // A MAUI app publishes through archives, signed per channel (ADR 0114), not to a folder.
        if (Codalus.Workbench.Mobile.MobileTargets.IsMobile(info))
        {
            OpenArchiveManager(project);
            return null;
        }

        return OpenManagement(
            "publish:" + project,
            () => new PublishViewModel(
                project,
                info.TargetFrameworks,
                profile => PublishAsync(project, profile),
                suggested => Dialogs.InputAsync(Localizer.Get("msg.publishing.newPublishProfile", "New Publish Profile"), Localizer.Get("msg.publishing.theProfilesNameItsFileIs", "The profile's name (its file is Properties/PublishProfiles/<name>.pubxml)."), suggested, text => string.IsNullOrWhiteSpace(text) || text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? Localizer.Get("msg.publishing.enterAFileName", "Enter a file name.") : null)),
            vm => "Publish " + vm.ProjectName);
    }

    /// <summary>Publishes <paramref name="project"/> with <paramref name="profile"/>; the result says where it went, or why not.</summary>
    public async Task<string> PublishAsync(string project, PublishProfile profile)
    {
        if (Builds.IsBuilding)
        {
            return Localizer.Get("msg.publishing.aBuildIsRunning", "A build is running: publish when it has finished.");
        }

        var container = profile.Target == PublishTarget.Container;
        var properties = PublishProfiles.Properties(profile, container ? ContainerEngine.Name : null);
        Workbench.Output.Show(Builds.Channel);
        var result = await Builds.BuildAsync(container ? BuildTargets.PublishContainer : BuildTargets.Publish, project, properties, CancellationToken.None).ConfigureAwait(true);
        var name = Path.GetFileNameWithoutExtension(project);
        if (result.Canceled)
        {
            return Localizer.Get("msg.publishing.thePublishWasCancelled", "The publish was cancelled.");
        }

        if (!result.Succeeded)
        {
            return Localizer.Format("msg.publishing.thePublishFailed", "The publish failed: {0} error(s), see the Error List and Output → Build.", result.Errors);
        }

        var warnings = result.Warnings > 0 ? Localizer.Format("msg.publishing.warningsInTheErrorList", " ({0} warning(s) in the Error List)", result.Warnings) : string.Empty;
        if (container)
        {
            var image = $"{(string.IsNullOrEmpty(profile.ContainerRegistry) ? string.Empty : profile.ContainerRegistry + "/")}{profile.ContainerRepository}:{profile.ContainerImageTag ?? "latest"}";
            _ = ContainersWindow.RefreshAsync();
            Workbench.Notifications.Info(Localizer.Format("msg.publishing.isPublishedAsTheImage", "{0} is published as the image {1}{2}.", name, image, warnings));
            return Localizer.Format("msg.publishing.publishedTheImage", "Published the image {0}{1}.", image, warnings);
        }

        var folder = PublishProfiles.OutputFolder(project, profile);
        var openFolder = Localizer.Get("msg.publishing.openFolder", "Open Folder");
        var notification = Workbench.Notifications.Info(Localizer.Format("msg.publishing.isPublishedTo", "{0} is published to {1}{2}.", name, folder, warnings), openFolder);
        _ = notification.Result.ContinueWith(
            t =>
            {
                if (t.Result == openFolder && Directory.Exists(folder))
                {
                    OpenExternalUrl(new Uri(folder + Path.DirectorySeparatorChar));
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.Default);
        return Localizer.Format("msg.publishing.publishedTo", "Published to {0}{1}.", folder, warnings);
    }
}
